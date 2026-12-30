using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Media;
using System.Windows.Threading;
using GlassIsland.App.Launcher;
using GlassIsland.App.Native;
using GlassIsland.Core;
using NAudio.CoreAudioApi;

namespace GlassIsland.App.Dock;

public sealed class DockBackend : IDockBackend, IDisposable
{
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    readonly DispatcherTimer _monitorTimer = new() { Interval = TimeSpan.FromMilliseconds(1500) };
    readonly WinEventProc _callback;
    readonly List<nint> _hooks = new();
    DockBar? _bar;
    DockApp[] _pins = [];
    DockGroup[] _groups = [];
    DockItem[] _items = [];
    Dictionary<nint, nint> _monitors = new();
    nint _active;
    Dictionary<string, ImageSource?> _icons = new();
    bool _enabled, _busy, _pending, _pinsLoaded;
    DockStatus? _status;
    long _statusTime;
    MMDevice? _audio;
    long _audioTime;
    Task? _audioRead;
    volatile Tuple<int, bool> _level = Tuple.Create(0, false);
    (bool Up, bool Wifi)? _network;
    volatile bool _networkDirty = true;

    public DockBackend()
    {
        NetworkChange.NetworkAddressChanged += NetworkChanged;
        NetworkChange.NetworkAvailabilityChanged += NetworkAvailabilityChanged;
        _callback = OnWindowEvent;
        _timer.Tick += (_, _) => { _timer.Stop(); Refresh(); };
        // Pencere ekran değiştirdi mi (Win+Shift+Ok, büyütme)? Konum bildirimi her harekette gelir ve pahalıdır;
        // izlenen birkaç pencerenin ekranına ara sıra bakmak çok daha ucuz.
        _monitorTimer.Tick += (_, _) =>
        {
            foreach (var (hwnd, monitor) in _monitors)
                if (MonitorOf(hwnd) != monitor) { Schedule(); return; }
        };
    }

    internal void Start(DockWindow dock, AppSettings settings)
    {
        _bar = new DockBar(dock);
        ApplySettings(settings);
    }

    public void ApplySettings(AppSettings settings)
    {
        _bar?.Apply(settings.Dock, settings.ReplaceTaskbar);
        if (_enabled == settings.Dock) return;
        _enabled = settings.Dock;
        if (!_enabled)
        {
            StopWatching();
            // Simgeler ve pencere listesi bellekte kalmasın; açılınca yeniden okunur.
            (_pins, _groups, _items, _monitors, _icons, _pinsLoaded) = ([], [], [], new(), new(), false);
            return;
        }

        Hook(3, 3); // EVENT_SYSTEM_FOREGROUND
        Hook(0x000B, 0x000B); // EVENT_SYSTEM_MOVESIZEEND
        Hook(0x16, 0x17); // MINIMIZESTART/END
        Hook(0x8000, 0x8003); // CREATE, DESTROY, SHOW, HIDE
        Hook(0x800C, 0x800C); // NAMECHANGE
        _monitorTimer.Start();
        Refresh();
    }

    void Hook(uint first, uint last)
    {
        var hook = SetWinEventHook(first, last, 0, _callback, 0, 0, 2 /* OUTOFCONTEXT | SKIPOWNPROCESS */);
        if (hook != 0) _hooks.Add(hook);
    }

    void OnWindowEvent(nint hook, uint kind, nint hwnd, int obj, int child, uint thread, uint time)
    {
        if (hwnd == 0 || obj != 0 || child != 0) return;
        // A destroyed HWND may no longer have an ancestor. Only tracked
        // top-level windows can disappear from the current snapshot.
        if (kind == 0x8001)
        {
            if (!_busy && !Array.Exists(_groups, g => g.Windows.Contains(hwnd))) return;
        }
        else if (kind >= 0x8000 && GetAncestor(hwnd, 2 /* GA_ROOT */) != hwnd) return;
        Schedule();
    }

    public bool CanTogglePin(DockItem item) =>
        item.Pinned || (Find(item) is { } group && DockInventory.CanPin(group.App));

    public bool TogglePin(DockItem item) => SavePin(item, item.Pinned ? null : _pins.Length);

    public bool MovePin(DockItem item, int index) => SavePin(item, index);

    bool SavePin(DockItem item, int? index)
    {
        if (!_pinsLoaded || Find(item) is not { } group || !CanTogglePin(item)) return false;
        var pins = _pins.Where(p => !StringComparer.OrdinalIgnoreCase.Equals(p.Id, item.Id)).ToList();
        if (index.HasValue)
        {
            var app = group.App;
            if (!item.Pinned && DockModel.PackageFolder(app.AppId) != null)
                app = app with { Shortcut = @"shell:AppsFolder\" + app.AppId };
            pins.Insert(Math.Clamp(index.Value, 0, pins.Count), app);
        }
        var updated = pins.ToArray();
        try
        {
            DockInventory.SavePins(updated);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        _pins = updated;
        Refresh();
        return true;
    }

    void Schedule()
    {
        // Coalesce events without starving updates during a continuous title change.
        if (_enabled && !_timer.IsEnabled) _timer.Start();
    }

    async void Refresh()
    {
        if (!_enabled) return;
        if (_busy) { _pending = true; return; }
        _busy = true;
        bool reload = !_pinsLoaded;
        var snapshot = _pins;
        var previous = _items.Select(i => i.Id).ToArray();
        var cache = _icons;
        try
        {
            var result = await Task.Run(() =>
            {
                var pins = reload ? DockInventory.Pins() : snapshot;
                var groups = DockInventory.Scan(pins, previous);
                var icons = groups.ToDictionary(g => g.App.Id, g =>
                    (!reload || g.App.Shortcut == null) && cache.TryGetValue(g.App.Id, out var icon)
                        ? icon : LoadIcon(g.App));
                return (pins, groups, icons);
            });
            if (!_enabled || snapshot != _pins) return;
            (_pins, _groups, _icons) = result;
            _pinsLoaded = true;
            var active = Foreground();
            var pinned = _pins.Select(p => p.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var items = _groups.Select(g => new DockItem(g.App.Id, g.App.Name, pinned.Contains(g.App.Id),
                g.Windows.Count != 0, g.Windows.Contains(active), g.Windows.Count)).ToArray();
            var monitors = _groups.SelectMany(g => g.Windows).ToDictionary(h => h, MonitorOf);
            bool changed = _active != active || !_items.SequenceEqual(items) || monitors.Count != _monitors.Count
                || monitors.Any(p => !_monitors.TryGetValue(p.Key, out var old) || old != p.Value);
            _monitors = monitors;
            _active = active;
            _items = items;
            if (changed)
            {
                Changed?.Invoke();
            }
        }
        finally
        {
            _busy = false;
            if (_pending) { _pending = false; Schedule(); }
        }
    }

    static ImageSource? LoadIcon(DockApp app)
    {
        if (app.AppId != null && ShellIcon.Load(@"shell:AppsFolder\" + app.AppId, 48) is { } image) return image;
        return (app.Shortcut == null ? null : ShellIcon.Load(app.Shortcut, 48))
            ?? (app.Exe == null ? null : ShellIcon.Load(app.Exe, 48));
    }

    public event Action? Changed;
    internal bool Enabled => _enabled;
    // MonitorFromWindow küçültülmüş pencerenin küçültülmeden önceki konumunu kullanır.
    static nint MonitorOf(nint hwnd) => Win32.MonitorFromWindow(hwnd, 2);

    public IReadOnlyList<DockItem> Items(nint monitor)
    {
        if (monitor == 0) return _items;
        var local = new List<DockItem>();
        for (int i = 0; i < _items.Length; i++)
        {
            var item = _items[i];
            int count = _groups[i].Windows.Count(h => _monitors.GetValueOrDefault(h) == monitor);
            if (item.Pinned || count > 0)
                local.Add(item with { Running = count > 0, WindowCount = count,
                    Active = item.Active && _monitors.GetValueOrDefault(_active) == monitor });
        }
        return local;
    }

    public IReadOnlyList<nint> Windows(DockItem item, nint monitor) =>
        Find(item)?.Windows.Where(h => Win32.IsWindow(h) && MonitorOf(h) == monitor).ToArray() ?? [];
    public ImageSource? Icon(DockItem item) => _icons.GetValueOrDefault(item.Id);
    DockGroup? Find(DockItem item) => Array.Find(_groups, g => g.App.Id == item.Id);

    static nint Foreground()
    {
        var hwnd = Win32.GetForegroundWindow();
        var root = GetAncestor(hwnd, 3 /* GA_ROOTOWNER */);
        return root == 0 ? hwnd : root;
    }

    nint[] _cycle = [];
    nint _lastTarget;

    public void Click(DockItem item, nint monitor)
    {
        if (Find(item) is not { } group) return;
        var windows = Windows(item, monitor).ToArray();
        if (windows.Length == 0)
        {
            var other = group.Windows.FirstOrDefault(Win32.IsWindow);
            if (other != 0) Win32.FocusWindow(other);
            else Launch(item);
            return;
        }
        var active = Foreground();
        // Keep a stable cycle even though focusing a window changes Z-order.
        if (_lastTarget != active || !_cycle.ToHashSet().SetEquals(windows)) _cycle = windows;
        int index = Array.IndexOf(_cycle, active);
        var decision = DockModel.Decide(windows.Length > 0, index >= 0, windows.Length, index);
        switch (decision.Action)
        {
            case DockAction.Launch: Launch(item); break;
            case DockAction.Minimize: ShowWindowAsync(active, 6 /* SW_MINIMIZE */); break;
            default:
                _lastTarget = decision.Action == DockAction.Activate ? windows[0] : _cycle[decision.Index];
                Win32.FocusWindow(_lastTarget);
                break;
        }
    }

    public void Launch(DockItem item)
    {
        if (Find(item)?.App is not { } app) return;
        if (app.Shortcut != null) StartFile(app.Shortcut);
        else Task.Run(() => StartApp(app));
    }

    /// <summary>Uygulamayı kısayolu olmadan açar. Uygulama listesini taradığı için arka planda çağrılır.</summary>
    internal static void StartApp(DockApp app)
    {
        // Listede olmayan bir kimliği kabuk sessizce yok sayar (Steam); hedefi uygulama listesinden çöz.
        var target = DockModel.LaunchTarget(app, DockInventory.Catalog(),
            Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        if ((target == null || !StartFile(target)) && app.Exe != null) StartFile(app.Exe);
    }

    public Task<IReadOnlyList<JumpCategory>> JumpList(DockItem item)
    {
        if (Find(item)?.App is not { } app) return Task.FromResult<IReadOnlyList<JumpCategory>>([]);
        return Task.Run(() =>
        {
            // Kimliği olmayan sabitlerde (Spotify, Cursor) Windows'un kullandığı kimlik, uygulama listesindeki karşılığıdır.
            var id = app.AppId ?? (app.Exe == null ? null : DockInventory.Catalog()
                .FirstOrDefault(c => string.Equals(c.Exe, app.Exe, StringComparison.OrdinalIgnoreCase)).Id);
            return Native.JumpList.Read(id);
        });
    }

    static bool StartFile(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
            return true;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; }
    }

    public void Close(DockItem item)
    {
        if (Find(item) is { } group)
            foreach (var hwnd in group.Windows) PostMessage(hwnd, 0x10 /* WM_CLOSE */, 0, 0);
    }

    public DockStatus Status()
    {
        if (_status != null && Environment.TickCount64 - _statusTime < 1000) return _status;
        // Windows'un ses hizmeti takılırsa bu okuma hiç dönmez; dock (ve görev çubuğu) onunla donmasın.
        // Takılıyken yeni okuma başlatılmaz, son bilinen düzey gösterilir.
        if (_audioRead is not { IsCompleted: false })
        {
            _audioRead = Task.Run(ReadVolume);
            _audioRead.Wait(50);
        }
        var (volume, muted) = _level;
        // Ağ bağdaştırıcılarını taramak pahalı: yalnızca Windows ağ değişti dediğinde yeniden tara.
        if (_network is not var (up, wifi) || _networkDirty)
        {
            _networkDirty = false;
            up = wifi = false;
            try
            {
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    up = true;
                    wifi |= nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
                }
            }
            catch (NetworkInformationException) { }
            _network = (up, wifi);
        }
        var power = SystemInformation.PowerStatus;
        var state = power.BatteryChargeStatus;
        var level = power.BatteryLifePercent;
        int? battery = state == BatteryChargeStatus.Unknown || state.HasFlag(BatteryChargeStatus.NoSystemBattery)
            || level is < 0 or > 1 ? null : (int)Math.Round(level * 100);
        _statusTime = Environment.TickCount64;
        return _status = new(volume, muted, up, wifi, battery, // Fişteyken dolu pil "şarj oluyor" bayrağı vermez; fişte olmayı da şarj sayıyoruz.
            battery != null && (state.HasFlag(BatteryChargeStatus.Charging) || power.PowerLineStatus == PowerLineStatus.Online));
    }

    void ReadVolume()
    {
        try
        {
            // Ses aygıtını önbellekte tut; varsayılan aygıt 10 sn'de bir yeniden alınır (her saniye COM nesnesi açma).
            if (_audio == null || Environment.TickCount64 - _audioTime > 10_000)
            {
                _audio?.Dispose();
                _audio = null;
                using var devices = new MMDeviceEnumerator();
                _audio = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                _audioTime = Environment.TickCount64;
            }
            var endpoint = _audio.AudioEndpointVolume;
            _level = Tuple.Create((int)Math.Round(100 * endpoint.MasterVolumeLevelScalar), endpoint.Mute);
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            _audio?.Dispose();
            _audio = null;
            _level = Tuple.Create(0, false);
        }
    }

    void StopWatching()
    {
        _timer.Stop();
        _monitorTimer.Stop();
        foreach (var hook in _hooks) UnhookWinEvent(hook);
        _hooks.Clear();
    }

    public void Dispose()
    {
        _enabled = false;
        _bar?.Dispose();
        StopWatching();
        NetworkChange.NetworkAddressChanged -= NetworkChanged;
        NetworkChange.NetworkAvailabilityChanged -= NetworkAvailabilityChanged;
        if (_audioRead is not { IsCompleted: false }) _audio?.Dispose();
    }

    void NetworkChanged(object? sender, EventArgs e) => _networkDirty = true;
    void NetworkAvailabilityChanged(object? sender, NetworkAvailabilityEventArgs e) => _networkDirty = true;

    delegate void WinEventProc(nint hook, uint kind, nint hwnd, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")]
    static extern nint SetWinEventHook(uint first, uint last, nint module, WinEventProc callback, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll")] static extern nint GetAncestor(nint hwnd, uint flags);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(nint hwnd, int command);
    [DllImport("user32.dll")] static extern bool PostMessage(nint hwnd, uint message, nint wParam, nint lParam);
}
