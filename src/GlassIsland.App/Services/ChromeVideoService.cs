using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using GlassIsland.App.Dock;
using GlassIsland.App.Native;
using GlassIsland.Core;

namespace GlassIsland.App.Services;

/// <summary>Adada yansıtılacak Chrome ya da Medya Oynatıcı penceresi ve pencereye göre video alanı.</summary>
internal sealed record ChromeVideo(nint Window, Win32.RECT Source, string Title);

/// <summary>
/// Google Chrome'da ya da Medya Oynatıcı'da oynayan bir video başka bir pencereyle örtüldüğünde video alanını bulur ve adaya bildirir.
/// </summary>
internal sealed class ChromeVideoService : IDisposable
{
    const uint GA_ROOT = 2;
    const uint OBJID_CLIENT = 0xFFFFFFFC;
    const int MaxFastRetries = 5;

    static readonly Condition RootWebAreaCondition = new AndCondition(
        new PropertyCondition(AutomationElement.AutomationIdProperty, "RootWebArea"),
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document));

    static readonly Condition MoviePlayerCondition =
        new PropertyCondition(AutomationElement.AutomationIdProperty, "movie_player");

    readonly IslandWindow _window;
    readonly CancellationTokenSource _stop = new();
    readonly object _gate = new();

    ChromeVideo? _last;
    int _covered;
    int _dismissSeq;
    int _seenSeq;
    string? _dismissedTitle;
    bool _started;
    bool _disposed;

    CacheKey _cacheKey;
    Win32.RECT? _cachedSource;
    // Chrome öndeyken sayfa kaydırılmış ya da oynatıcı büyümüş olabilir: yeniden örtülünce yer bir kez daha ölçülür.
    bool _stale;
    int _searchFailures;
    DateTime _nextSearchAt;

    public ChromeVideoService(IslandWindow window)
    {
        _window = window;
        _window.VideoDismissed += OnDismissed;
    }

    /// <summary>Arka plan yoklama döngüsünü başlatır.</summary>
    public void Start()
    {
        lock (_gate)
        {
            if (_started || _disposed) return;
            _started = true;
        }
        _ = Task.Run(Loop);
    }

    async Task Loop()
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
            while (await timer.WaitForNextTickAsync(_stop.Token))
                Tick();
        }
        catch (OperationCanceledException) { }
        finally
        {
            _stop.Dispose();
        }
    }

    void OnDismissed()
    {
        lock (_gate)
        {
            _dismissSeq++;
            _dismissedTitle = _last?.Title ?? _window.Machine.Media?.Title;
            _last = null;
        }
    }

    void ClearDismissed()
    {
        lock (_gate) _dismissedTitle = null;
    }

    void Tick()
    {
        int seq;
        lock (_gate)
        {
            if (_disposed) return;
            seq = _dismissSeq;
        }

        if (seq != _seenSeq)
        {
            _seenSeq = seq;
            _covered = 0;
        }

        ChromeVideo? found = null;
        try
        {
            found = Poll();
        }
        catch (Exception)
        {
            _covered = 0;
            found = null;
        }

        Publish(found, seq);
    }

    void Publish(ChromeVideo? video, int seq)
    {
        lock (_gate)
        {
            if (_disposed || seq != _dismissSeq) return;
            if (Equals(video, _last)) return;
            _last = video;
        }

        _window.Dispatcher.BeginInvoke(() =>
        {
            lock (_gate)
            {
                if (_disposed || seq != _dismissSeq) return;
            }
            _window.SetVideo(video);
        });
    }

    ChromeVideo? Poll()
    {
        var media = _window.Machine.Media;
        if (media is not { IsPlaying: true } || string.IsNullOrWhiteSpace(media.Title))
        {
            _covered = 0;
            return null;
        }

        // Parça başlığı değiştiyse kullanıcı gizlemesi biter.
        string? dismissedTitle;
        lock (_gate)
        {
            if (_dismissedTitle != null && !string.Equals(_dismissedTitle, media.Title, StringComparison.Ordinal))
                _dismissedTitle = null;
            dismissedTitle = _dismissedTitle;
        }

        if (media.IsPlayerVideo) return PollPlayer(media.Title, dismissedTitle != null);

        bool titled = TryFindChromeWindow(media.Title, out nint chrome, out string windowTitle, out Win32.RECT windowRect);
        // Kimi site videonun adını sekme başlığından farklı bildirir: en öndeki Chrome penceresinde hareket aranır.
        if (!titled && !(media.IsChrome && TryFindUntitledChrome(out chrome, out windowTitle, out windowRect)))
        {
            _covered = 0;
            return null;
        }

        var key = new CacheKey(chrome, windowTitle, windowRect.Right - windowRect.Left, windowRect.Bottom - windowRect.Top);
        if (key != _cacheKey)
        {
            _cacheKey = key;
            _cachedSource = null;
            _searchFailures = 0;
            _nextSearchAt = DateTime.MinValue;
        }

        // Video dikdörtgeni biliniyorsa örtülme doğrudan video alanında ölçülür.
        if (_cachedSource is { } knownSource)
        {
            if (!IsCovered(chrome, Offset(windowRect, knownSource)))
            {
                ClearDismissed();
                _stale = true;
                _covered = 0;
                return null;
            }

            if (dismissedTitle != null)
            {
                _covered = 0;
                return null;
            }

            _covered++;
            if (_covered < 2) return null;
            if (!_stale) return new ChromeVideo(chrome, knownSource, media.Title);
            _stale = false;
            _cachedSource = null;
            _searchFailures = 0;
            _nextSearchAt = DateTime.MinValue;
        }

        // Video alanı henüz bilinmiyor; Chrome açıkken UI Automation araması yapılmaz.
        if (!IsCovered(chrome, windowRect))
        {
            ClearDismissed();
            _covered = 0;
            return null;
        }

        if (dismissedTitle != null)
        {
            _covered = 0;
            return null;
        }

        _covered++;

        var now = DateTime.UtcNow;
        if (now >= _nextSearchAt)
        {
            // Adı eşleşen sekme varsa video öndeki sayfada değil, arka plandaki o sekmededir.
            var foundSource = !titled && HasMatchingChromeTab(media.Title) ? null : FindVideoRelative(chrome, windowRect, !titled);
            now = DateTime.UtcNow; // hareket araması birkaç saniye sürer
            if (foundSource is { } relative)
            {
                _cachedSource = relative;
                _searchFailures = 0;
                if (!IsCovered(chrome, Offset(windowRect, relative)))
                {
                    ClearDismissed();
                    _covered = 0;
                    return null;
                }
                return _covered >= 2 ? new ChromeVideo(chrome, relative, media.Title) : null;
            }

            _searchFailures++;
            _nextSearchAt = now + TimeSpan.FromSeconds(_searchFailures <= MaxFastRetries ? 1 : 30);
        }

        return null;
    }

    /// <summary>Medya Oynatıcı'da video pencerenin tamamını kaplar; yerini aramak gerekmez.</summary>
    ChromeVideo? PollPlayer(string title, bool dismissed)
    {
        bool found = TryFindPlayerWindow(out nint player, out var windowRect, out var source);
        bool covered = found && IsCovered(player, Offset(windowRect, source));
        if (found && !covered) ClearDismissed();
        _covered = covered && !dismissed ? _covered + 1 : 0;
        return _covered >= 2 ? new ChromeVideo(player, source, title) : null;
    }

    static bool TryFindPlayerWindow(out nint player, out Win32.RECT windowRect, out Win32.RECT source)
    {
        nint frame = 0;
        Win32.RECT outer = default, inner = default;
        Win32.EnumWindows((hwnd, _) =>
        {
            if (!Win32.IsWindowVisible(hwnd) || Win32.IsIconic(hwnd) || GetClass(hwnd) != "ApplicationFrameWindow" || IsCloaked(hwnd))
                return true;
            // Mağaza uygulamasının dış çerçevesi Windows'undur; asıl uygulama içindeki CoreWindow'dan anlaşılır.
            EnumChildWindows(hwnd, (child, _) =>
            {
                if (GetClass(child) != "Windows.UI.Core.CoreWindow" || !IsProcess(child, "Microsoft.Media.Player")
                    || !Win32.GetWindowRect(hwnd, out outer) || !Win32.GetWindowRect(child, out inner))
                    return true;
                frame = hwnd;
                return false;
            }, IntPtr.Zero);
            return frame == 0;
        }, IntPtr.Zero);

        player = frame;
        windowRect = outer;
        source = new Win32.RECT
        {
            Left = inner.Left - outer.Left,
            Top = inner.Top - outer.Top,
            Right = inner.Right - outer.Left,
            Bottom = inner.Bottom - outer.Top,
        };
        return frame != 0;
    }

    static bool TryFindChromeWindow(string mediaTitle, out nint chosen, out string title, out Win32.RECT rect)
    {
        nint matchedHwnd = 0;
        string matchedTitle = "";
        Win32.RECT matchedRect = default;

        Win32.EnumWindows((hwnd, _) =>
        {
            if (!Win32.IsWindowVisible(hwnd) || Win32.IsIconic(hwnd))
                return true;
            if (GetClass(hwnd) != "Chrome_WidgetWin_1")
                return true;
            if (IsCloaked(hwnd))
                return true;

            string windowTitle = GetTitle(hwnd);
            if (!VideoMirror.TitleMatches(windowTitle, mediaTitle))
                return true;
            if (!IsProcess(hwnd, "chrome"))
                return true;
            if (!Win32.GetWindowRect(hwnd, out var windowRect))
                return true;
            if (windowRect.Right <= windowRect.Left || windowRect.Bottom <= windowRect.Top)
                return true;

            matchedHwnd = hwnd;
            matchedTitle = windowTitle;
            matchedRect = windowRect;
            return false;
        }, IntPtr.Zero);

        chosen = matchedHwnd;
        title = matchedTitle;
        rect = matchedRect;
        return chosen != 0;
    }

    static bool IsCloaked(nint hwnd) =>
        Win32.DwmGetWindowAttribute(hwnd, Win32.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0
        && cloaked != 0;

    static bool IsProcess(nint hwnd, string name)
    {
        if (Win32.GetWindowThreadProcessId(hwnd, out uint pid) == 0) return false;
        var exe = DockInventory.ImagePath(pid);
        return string.Equals(Path.GetFileNameWithoutExtension(exe), name, StringComparison.OrdinalIgnoreCase);
    }

    static Win32.RECT Offset(Win32.RECT windowRect, Win32.RECT relative) => new()
    {
        Left = windowRect.Left + relative.Left,
        Top = windowRect.Top + relative.Top,
        Right = windowRect.Left + relative.Right,
        Bottom = windowRect.Top + relative.Bottom,
    };

    static bool IsCovered(nint chrome, Win32.RECT rect)
    {
        int width = rect.Right - rect.Left;
        int height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0) return false;

        int visible = 0;
        uint ownPid = (uint)Environment.ProcessId;
        for (int y = 1; y <= 5; y += 2)
        {
            for (int x = 1; x <= 5; x += 2)
            {
                var point = new POINT(rect.Left + width * x / 6, rect.Top + height * y / 6);
                var hit = WindowFromPoint(point);
                var root = hit != 0 ? GetAncestor(hit, GA_ROOT) : 0;
                if (root == chrome || (root != 0 && Win32.GetWindowThreadProcessId(root, out uint pid) != 0 && pid == ownPid))
                    visible++;
            }
        }

        return VideoMirror.IsCovered(visible, 9);
    }

    /// <summary>Chrome'un görünür içerik penceresinde video dikdörtgenini bulup pencereye göre döndürür.</summary>
    Win32.RECT? FindVideoRelative(nint chrome, Win32.RECT windowRect, bool untitled)
    {
        var children = new List<nint>();
        EnumChildWindows(chrome, (child, _) =>
        {
            if (Win32.IsWindowVisible(child) && GetClass(child) == "Chrome_RenderWidgetHostHWND")
                children.Add(child);
            return true;
        }, IntPtr.Zero);

        foreach (var child in children)
        {
            var screenRect = FindVideoInRenderHost(child, chrome, windowRect, untitled);
            if (screenRect is not { } found) continue;

            var currentWindow = Win32.GetWindowRect(chrome, out var latest) ? latest : windowRect;
            var relative = new Win32.RECT
            {
                Left = found.Left - currentWindow.Left,
                Top = found.Top - currentWindow.Top,
                Right = found.Right - currentWindow.Left,
                Bottom = found.Bottom - currentWindow.Top,
            };
            if (relative.Right > relative.Left && relative.Bottom > relative.Top)
                return relative;
        }

        return null;
    }

    (int Left, int Top, int Right, int Bottom)? FindVideoInRenderHost(nint child, nint chrome, Win32.RECT windowRect, bool untitled)
    {
        try
        {
            WakeMsaa(child);
            var root = AutomationElement.FromHandle(child);
            if (root == null) return null;

            var page = root.FindFirst(TreeScope.Subtree, RootWebAreaCondition);
            if (page == null || !TryToRect(page.Current.BoundingRectangle, out var pageRect))
                return null;

            var player = untitled ? null : page.FindFirst(TreeScope.Subtree, MoviePlayerCondition);
            if (player != null && TryToRect(player.Current.BoundingRectangle, out var playerRect))
            {
                if (VideoMirror.Clip(playerRect, pageRect) is { } clippedPlayer)
                    return clippedPlayer;
            }

            var candidates = FindCandidates(page, pageRect);
            var motion = WindowMotion.Find(chrome, windowRect, pageRect, () =>
            {
                lock (_gate) return _disposed;
            });
            if (motion is { } moving)
                return VideoMirror.Clip(VideoMirror.Snap(moving, candidates.ConvertAll(c => c.Rect), pageRect), pageRect);
            return untitled ? null : LargestHinted(candidates);
        }
        catch (Exception e) when (e is ElementNotAvailableException or COMException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    static (int Left, int Top, int Right, int Bottom)? LargestHinted(List<((int Left, int Top, int Right, int Bottom) Rect, bool Hinted)> candidates)
    {
        (int Left, int Top, int Right, int Bottom)? best = null;
        long area = 0;
        foreach (var (rect, hinted) in candidates)
        {
            if (!hinted) continue;
            long candidateArea = (long)(rect.Right - rect.Left) * (rect.Bottom - rect.Top);
            if (candidateArea > area) { area = candidateArea; best = rect; }
        }
        return best;
    }

    static List<((int Left, int Top, int Right, int Bottom) Rect, bool Hinted)> FindCandidates(AutomationElement page,
        (int Left, int Top, int Right, int Bottom) pageRect)
    {
        var cache = new CacheRequest
        {
            TreeScope = TreeScope.Element,
            AutomationElementMode = AutomationElementMode.None,
        };
        cache.Add(AutomationElement.AutomationIdProperty);
        cache.Add(AutomationElement.ClassNameProperty);
        cache.Add(AutomationElement.NameProperty);
        cache.Add(AutomationElement.BoundingRectangleProperty);

        AutomationElementCollection? descendants;
        using (cache.Activate())
        {
            descendants = page.FindAll(TreeScope.Descendants, Condition.TrueCondition);
        }
        var result = new List<((int Left, int Top, int Right, int Bottom) Rect, bool Hinted)>();
        if (descendants == null) return result;

        int pageWidth = pageRect.Right - pageRect.Left;
        int pageHeight = pageRect.Bottom - pageRect.Top;

        foreach (AutomationElement element in descendants)
        {
            var info = element.Cached;
            if (!TryToRect(info.BoundingRectangle, out var rect))
                continue;

            int width = rect.Right - rect.Left;
            int height = rect.Bottom - rect.Top;
            if (width < 120 || height < 68 || width > pageWidth || height > pageHeight)
                continue;

            if (VideoMirror.Clip(rect, pageRect) is not { } clipped)
                continue;

            result.Add((clipped, HasVideoHint(info.AutomationId) || HasVideoHint(info.ClassName) || HasVideoHint(info.Name)));
        }
        return result;
    }

    static bool TryFindUntitledChrome(out nint chosen, out string title, out Win32.RECT rect)
    {
        nint found = 0;
        Win32.RECT foundRect = default;
        Win32.EnumWindows((hwnd, _) =>
        {
            if (!Win32.IsWindowVisible(hwnd) || Win32.IsIconic(hwnd) || GetClass(hwnd) != "Chrome_WidgetWin_1" || IsCloaked(hwnd) || !IsProcess(hwnd, "chrome") || !Win32.GetWindowRect(hwnd, out var r)) return true;
            if (r.Right <= r.Left || r.Bottom <= r.Top) return true;
            // Chrome'un balonları da aynı sınıftan ayrı pencerelerdir ("Sayfalar geri yüklensin mi?").
            if (!GetTitle(hwnd).Contains(" - Google Chrome", StringComparison.Ordinal)) return true;
            found = hwnd; foundRect = r; return false;
        }, IntPtr.Zero);
        chosen = found; title = found == 0 ? "" : GetTitle(found); rect = foundRect;
        return found != 0;
    }

    static bool HasMatchingChromeTab(string title)
    {
        bool matched = false;
        Win32.EnumWindows((hwnd, _) =>
        {
            if (!Win32.IsWindowVisible(hwnd) || Win32.IsIconic(hwnd) || GetClass(hwnd) != "Chrome_WidgetWin_1" || IsCloaked(hwnd) || !IsProcess(hwnd, "chrome")) return true;
            try
            {
                var root = AutomationElement.FromHandle(hwnd);
                var tabs = root?.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));
                if (tabs == null) return true;
                foreach (AutomationElement tab in tabs)
                    if (VideoMirror.TitleMatches(tab.Current.Name, title)) { matched = true; return false; }
            }
            catch (Exception e) when (e is ElementNotAvailableException or COMException or InvalidOperationException) { }
            return true;
        }, IntPtr.Zero);
        return matched;
    }

    // Chrome erişilebilirlik ağacını yalnızca MSAA sorgusu geldikten sonra oluşturur.
    static void WakeMsaa(nint hwnd)
    {
        try
        {
            if (AccessibleObjectFromWindow(hwnd, OBJID_CLIENT, typeof(IAccessible).GUID, out var acc) < 0 || acc == null)
                return;
            try
            {
                _ = acc.get_accName(0, out _);
                _ = acc.get_accChildCount(out _);
            }
            finally
            {
                Marshal.ReleaseComObject(acc);
            }
        }
        catch (Exception e) when (e is COMException or InvalidCastException) { }
    }

    static bool HasVideoHint(string? text) =>
        !string.IsNullOrEmpty(text)
        && (text.Contains("video", StringComparison.OrdinalIgnoreCase)
            || text.Contains("player", StringComparison.OrdinalIgnoreCase));

    static bool TryToRect(System.Windows.Rect rect, out (int Left, int Top, int Right, int Bottom) result)
    {
        result = default;
        if (rect.IsEmpty
            || double.IsNaN(rect.Left) || double.IsNaN(rect.Top) || double.IsNaN(rect.Width) || double.IsNaN(rect.Height)
            || double.IsInfinity(rect.Left) || double.IsInfinity(rect.Top) || double.IsInfinity(rect.Width) || double.IsInfinity(rect.Height)
            || rect.Width <= 0 || rect.Height <= 0)
            return false;

        result = (
            (int)Math.Round(rect.Left),
            (int)Math.Round(rect.Top),
            (int)Math.Round(rect.Right),
            (int)Math.Round(rect.Bottom));
        return result.Right > result.Left && result.Bottom > result.Top;
    }

    static string GetTitle(nint hwnd)
    {
        var buffer = new StringBuilder(1024);
        Win32.GetWindowText(hwnd, buffer, buffer.Capacity);
        return buffer.ToString();
    }

    static string GetClass(nint hwnd)
    {
        var buffer = new StringBuilder(256);
        Win32.GetClassName(hwnd, buffer, buffer.Capacity);
        return buffer.ToString();
    }

    public void Dispose()
    {
        bool started;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            started = _started;
            _last = null;
        }

        _window.VideoDismissed -= OnDismissed;
        _stop.Cancel();
        if (!started) _stop.Dispose();
        _window.Dispatcher.BeginInvoke(() => _window.SetVideo(null));
    }

    readonly record struct CacheKey(nint Window, string Title, int Width, int Height);

    [StructLayout(LayoutKind.Sequential)]
    struct POINT
    {
        public int X;
        public int Y;

        public POINT(int x, int y)
        {
            X = x;
            Y = y;
        }
    }

    [ComImport, Guid("618736e0-3c3d-11cf-810c-00aa00389b71"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    interface IAccessible
    {
        [PreserveSig] int get_accParent([MarshalAs(UnmanagedType.IDispatch)] out object? parent);
        [PreserveSig] int get_accChildCount(out int count);
        [PreserveSig] int get_accChild([MarshalAs(UnmanagedType.Struct)] object child, [MarshalAs(UnmanagedType.IDispatch)] out object? disp);
        [PreserveSig] int get_accName([MarshalAs(UnmanagedType.Struct)] object child, [MarshalAs(UnmanagedType.BStr)] out string? name);
    }

    [DllImport("user32.dll")]
    static extern bool EnumChildWindows(nint parent, Win32.EnumWindowsProc callback, nint data);

    [DllImport("user32.dll")]
    static extern nint WindowFromPoint(POINT point);

    [DllImport("user32.dll")]
    static extern nint GetAncestor(nint hwnd, uint flags);

    [DllImport("oleacc.dll")]
    static extern int AccessibleObjectFromWindow(nint hwnd, uint objectId, in Guid riid, out IAccessible? accessible);
}
