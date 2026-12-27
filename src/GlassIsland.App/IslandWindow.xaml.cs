using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using System.Windows.Threading;
using GlassIsland.App.Native;
using GlassIsland.App.Services;
using GlassIsland.Core;

namespace GlassIsland.App;

public partial class IslandWindow : Window
{
    // XAML'deki ölçüler; pencere bunun _size katıdır.
    const double BaseWidth = 500, BaseHeight = 344;
    const double MaxEar = 10;

    static readonly SolidColorBrush DoneBrush = Frozen(Color.FromRgb(0x6E, 0xE7, 0x9C));
    static readonly SolidColorBrush UnseenBrush = Frozen(Color.FromRgb(0x5B, 0xA8, 0xFF));
    static readonly SolidColorBrush ErrorBrush = Frozen(Color.FromRgb(0xFF, 0x7A, 0x7A));
    static readonly SolidColorBrush WaitingBrush = Frozen(Color.FromRgb(0xFF, 0xB5, 0x47));
    static readonly SolidColorBrush AlertLowLightBrush = Frozen(Color.FromRgb(0xD9, 0x77, 0x06));
    static readonly SolidColorBrush AlertResetLightBrush = Frozen(Color.FromRgb(0x1A, 0x8C, 0x49));
    static readonly Brush ResetRimDark = FrozenRim(
        Color.FromArgb(0xE0, 0x6E, 0xE7, 0x9C),
        Color.FromArgb(0x66, 0x6E, 0xE7, 0x9C),
        Color.FromArgb(0x99, 0x6E, 0xE7, 0x9C));
    static readonly Brush ResetRimLight = FrozenRim(
        Color.FromArgb(0xE6, 0x1A, 0x8C, 0x49),
        Color.FromArgb(0x88, 0x1A, 0x8C, 0x49),
        Color.FromArgb(0xB8, 0x1A, 0x8C, 0x49));

    enum RimAccent { Normal, Orange, Green }

    public IslandStateMachine Machine { get; } = new();

    public event Action? PlayPauseRequested;
    public event Action? NextRequested;
    public event Action? PreviousRequested;
    public event Action<TimeSpan>? SeekRequested;
    /// <summary>Çalan parçanın konumu ve süresi (MediaService bağlar).</summary>
    internal Func<Notch.MediaTimeline?>? ReadTimeline { get; set; }
    /// <summary>Şarkı sözü aranacak parça.</summary>
    internal SongQuery? Song { get; private set; }
    internal event Action? SongChanged;

    internal void SetSong(SongQuery? song)
    {
        if (Song == song) return;
        Song = song;
        SetLyrics(null);
        SongChanged?.Invoke();
    }

    /// <summary>Şarkı sözleri özelliği açık: sözü olmayan şarkıda da ada uzar, şarkının adı yazar.</summary>
    internal bool LyricsOn { get; set; }

    internal void SetLyrics(IReadOnlyList<LyricLine>? lines)
    {
        _lyrics = lines is { Count: > 0 } ? lines : null;
        if (_lyrics == null)
        {
            LyricText.Text = "";
            View<Notch.MediaPage>()?.SetLyric(null, "");
        }
        Refresh();
    }

    // Başlatıcının medya düğmeleri aynı olayları kullanır.
    public void RequestPlayPause() => PlayPauseRequested?.Invoke();
    public void RequestSeek(TimeSpan position) => SeekRequested?.Invoke(position);
    public void RequestNext() => NextRequested?.Invoke();
    public void RequestPrevious() => PreviousRequested?.Invoke();

    /// <summary>Çalan medyanın kapak resmi (yoksa null).</summary>
    public BitmapSource? Artwork { get; private set; }
    /// <summary>Kullanıcı adadaki yapay zeka durumuna tıkladı (ör. Claude penceresini öne getirmek için).</summary>
    public event Action<AiStatus>? AiActivated;

    /// <summary>Kontrol merkezinden ekran görüntüsü istendi.</summary>
    public event Action? SnipRequested;

    /// <summary>Kullanıcı izin isteğini terminalde yanıtlamak istedi.</summary>
    public event Action<PermissionRequest>? PermissionTerminalRequested;

    /// <summary>Kullanıcı oturum listesinde bir oturumun penceresini istedi.</summary>
    public event Action<AiSession>? SessionActivated;

    /// <summary>Kullanıcı adadaki videoyu × düğmesiyle gizledi.</summary>
    internal event Action? VideoDismissed;
    /// <summary>Kullanıcı videonun boyunu değiştirdi; ayar kaydedilmeli.</summary>
    internal event Action? VideoResized;

    internal FileShelf Shelf { get; } = new(FileShelf.DefaultPath);
    internal ClipboardHistory Clipboard { get; } = new();
    internal NoteList Notes { get; } = new(NoteList.DefaultPath);

    AppSettings _settings;
    IntPtr _hwnd;
    string _screen = "";
    double _size = 1, _maxRadius = 24;
    // Büyütülen video sığsın diye pencere yalnızca video görünürken genişler.
    double _baseWidth = BaseWidth, _baseHeight = BaseHeight;
    double _curW, _curH, _targetW, _targetH;
    bool _animating, _hovered, _panelOpen, _fullscreen;
    IslandPage _page = IslandPage.Controls;
    DateTime _batteryReadAt;
    bool _idleExtras, _idleWork, _sawSessions;
    AiMark _mark;
    RimAccent _rimAccent;
    TimeSpan _lastFrame;
    IslandView _view = new(IslandViewKind.Idle);
    ChromeVideo? _video;
    Notch.VideoThumbnail? _videoThumbnail;
    FrameworkElement? _shownPanel;
    readonly FrameworkElement[] _panels;
    PathGeometry? _currentGeometry;
    (double W, double H, double ScaleX, double ScaleY)? _lastRegionKey;
    readonly Brush? _normalRimBrush;
    readonly Brush _waitingRimDark;
    readonly Brush _waitingRimLight;
    readonly DispatcherTimer _tick;
    IReadOnlyList<LyricLine>? _lyrics;
    bool LyricsReady => LyricsOn && Song != null && Machine.Media is { IsPlaying: true } && !_fullscreen && !Machine.DoNotDisturb;
    readonly RotateTransform _discSpin = new();
    // Fare ayrıldı mı diye bakan kısa zamanlayıcı (bkz. Island_MouseLeave).
    readonly DispatcherTimer _leaveCheck = new() { Interval = TimeSpan.FromMilliseconds(40) };
    DateTime? _outsideSince;
    AppNotice? _measuredNotice;
    bool _measuredNoticeEnglish;
    double _measuredNoticeHeight = IslandLayout.NoticeHeight;
    (AppNotice Notice, bool Expanded, bool English)? _appliedNotice;

    public IslandWindow(AppSettings settings)
    {
        _settings = settings;
        _screen = settings.IslandScreen;
        Machine.DoNotDisturb = settings.DoNotDisturb;
        InitializeComponent();
        Pet.Room = PetRoom;
        IdleWork.SizeChanged += IdleContent_SizeChanged;
        IdleExtras.SizeChanged += IdleContent_SizeChanged;
        _beat.Tick += (_, _) => Beat();
        IdleDisc.Spin = _discSpin;
        CompactDisc.Spin = _discSpin;
        BubbleDisc.Spin = _discSpin;

        _panels = new FrameworkElement[]
        {
            IdlePanel, MediaCompact, PagesPanel, AiPanel, VideoPanel, LevelPanel, BatteryPanel, LimitAlertPanel, PermissionPage, QuestionPage, TimerPanel, ReminderPanel, NoticePanel, DevicePanel, UpdatePanel, DownloadPanel
        };

        var (initW, initH) = IslandLayout.SizeFor(_view, false, false);
        _curW = _targetW = initW;
        _curH = _targetH = initH;

        _normalRimBrush = ShapeRim.Stroke;
        _waitingRimDark = TryFindResource("WaitingRimBrush") as Brush ?? WaitingBrush;
        _waitingRimLight = TryFindResource("WaitingRimBrushLight") as Brush ?? WaitingBrush;

        Lang.Changed += () =>
        {
            ExpandTabs(_tabsExpanded, animate: false);
            if (_panelOpen) SetPage(_page, 0);
            Refresh();
        };

        PermissionPage.Answered += (ticket, answer) => Machine.Permissions.Answer(ticket, answer, DateTime.UtcNow);
        QuestionPage.Answered += (ticket, choices) => Machine.Permissions.Answer(ticket, choices, DateTime.UtcNow);
        PermissionPage.TerminalRequested += AnswerInTerminal;
        QuestionPage.TerminalRequested += AnswerInTerminal;

        Closed += (_, _) => View<Notch.ShelfPage>()?.StopReceiving();
        AddHandler(Notch.EditBox.EditRequested, new RoutedEventHandler((_, e) => BeginEdit((Notch.EditBox)e.OriginalSource)));
        AddHandler(Notch.EditBox.EditEnded, new RoutedEventHandler((_, _) => EndEdit(returnFocus: true)));
        Deactivated += (_, _) => EndEdit(returnFocus: false);
        Machine.Timer.Finished += _ => System.Media.SystemSounds.Exclamation.Play();

        SourceInitialized += OnSourceInitialized;
        // Şekil boşken yapılan ilk yerleşim 0x0 kırpma bırakıyor ve boy değişene kadar çizilmiyor; bu yüzden şimdiden ver.
        ApplySize();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.BeginInvoke(PositionWindow);
        Closed += (_, _) =>
        {
            _beat.Stop();
            Roam.Stop();
            _videoThumbnail?.Dispose();
            _videoThumbnail = null;
        };

        _leaveCheck.Tick += (_, _) => CheckLeave();
        _videoSave.Tick += (_, _) => { _videoSave.Stop(); VideoResized?.Invoke(); };
        _tick = new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Background, (_, _) => OnTick(), Dispatcher);
    }

    void AnswerInTerminal(PermissionTicket ticket)
    {
        Machine.Permissions.Dismiss(ticket);
        PermissionTerminalRequested?.Invoke(ticket.Request);
    }

    static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    static LinearGradientBrush FrozenRim(Color top, Color mid, Color bottom)
    {
        var b = new LinearGradientBrush(
            new GradientStopCollection
            {
                new GradientStop(top, 0),
                new GradientStop(mid, 0.5),
                new GradientStop(bottom, 1),
            },
            new Point(0, 0),
            new Point(0, 1));
        b.Freeze();
        return b;
    }

    void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        if (HwndSource.FromHwnd(_hwnd) is { } src) src.CompositionTarget.BackgroundColor = Colors.Transparent;
        Glass.PrepareWindow(_hwnd);
        PositionWindow();
        ApplySettings(_settings);
        ApplySize();
        _tick.Start();
    }

    void PositionWindow()
    {
        if (_hwnd == IntPtr.Zero) return;
        var screen = IslandLayout.PickScreen(System.Windows.Forms.Screen.AllScreens, s => s.DeviceName, s => s.Primary, _settings.IslandScreen);
        var b = screen.Bounds;
        var monitor = Win32.MonitorFromPoint(new System.Drawing.Point(b.Left + b.Width / 2, b.Top + b.Height / 2), 2);
        double scale = Win32.GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : VisualTreeHelper.GetDpi(this).DpiScaleX;
        var (x, y, w, h) = IslandLayout.WindowBounds((b.Left, b.Top, b.Width, b.Height), Width, Height, scale);
        // Başka ölçekli ekrana geçerken WPF pencereyi bir kez kendisi boyutlandırır; ikinci çağrı yeri kesinleştirir.
        for (int i = 0; i < 2; i++) Win32.SetWindowPos(_hwnd, 0, x, y, w, h, 0x14 /* NOZORDER | NOACTIVATE */);
        ApplySize();
        UpdateRegion(force: true);
    }

    public void ApplySettings(AppSettings settings)
    {
        _settings = settings;
        if (settings.IslandScreen != _screen)
        {
            _screen = settings.IslandScreen;
            PositionWindow();
        }
        Machine.DoNotDisturb = settings.DoNotDisturb;
        Machine.ShowAi = settings.Uses(IslandPage.Ai);
        // Kapalı ada yalnızca hatırlatma saatlerine bakar.
        _tick.Interval = TimeSpan.FromMilliseconds(settings.Island ? 200 : 1000);
        ApplyPages();
        ApplyLook();
        bool light = settings.LightGlass;
        Foreground = new SolidColorBrush(light ? Color.FromRgb(0x14, 0x16, 0x1C) : Color.FromRgb(0xF5, 0xF7, 0xFF));
        // Windows'un akrilik bulanıklığı pencere bölgesini yok sayıp tüm pencereyi kare boyuyor; bu yüzden kullanılmıyor.
        // Cam efekti açıksa yarı saydam dolgu (arkası soluk görünür), kapalıysa neredeyse opak.
        ShapeFill.Fill = GlassPaint.Fill(settings, GlassPaint.SurfaceAlpha(settings)) ?? new SolidColorBrush(settings.Acrylic
            ? (light ? Color.FromArgb(0xD0, 0xF4, 0xF6, 0xFA) : Color.FromArgb(0xEB, 0x0A, 0x0B, 0x0F))
            : (light ? Color.FromArgb(0xF2, 0xF4, 0xF6, 0xFA) : Color.FromArgb(0xFF, 0x0A, 0x0B, 0x0F)));
        ApplyClearBacking();
        ApplyRims();
        ApplyTextShadow();
        if (!settings.UsesClipboard()) Clipboard.Clear(keepPinned: settings.ClipboardHistory);
        if (_hwnd != IntPtr.Zero) Refresh();
    }

    /// <summary>Kapalı adada civcivin yanındaki boş yer: sağdaysa artı, soldaysa eksi.</summary>
    double PetRoom()
    {
        var bounds = Pet.TransformToAncestor(IdlePanel).TransformBounds(new Rect(0, 0, Pet.ActualWidth, Pet.ActualHeight));
        double left = bounds.Left, right = IdlePanel.ActualWidth - bounds.Right;
        foreach (var child in IdlePanel.Children)
        {
            if (child is not FrameworkElement other || other == Pet || other.Visibility != Visibility.Visible || other.ActualWidth <= 0) continue;
            var rect = other.TransformToAncestor(IdlePanel).TransformBounds(new Rect(0, 0, other.ActualWidth, other.ActualHeight));
            if (rect.Right <= bounds.Left) left = Math.Min(left, bounds.Left - rect.Right);
            else if (rect.Left >= bounds.Right) right = Math.Min(right, rect.Left - bounds.Right);
        }
        left = Math.Max(0, left - 6);
        right = Math.Max(0, right - 6);
        return right >= left ? right : -left;
    }

    void IdleContent_SizeChanged(object sender, SizeChangedEventArgs e) => Pet.KeepWithin(PetRoom());

    /// <summary>Vurgu rengi, boy, köşeler ve evcil hayvan.</summary>
    void ApplyLook()
    {
        var accent = IslandLook.Accent(_settings.Accent);
        Resources["AccentBrush"] = Frozen(Color.FromRgb((byte)accent.Soft.R, (byte)accent.Soft.G, (byte)accent.Soft.B));
        Resources["AccentFillBrush"] = Frozen(Color.FromRgb((byte)accent.Strong.R, (byte)accent.Strong.G, (byte)accent.Strong.B));
        var pet = _settings.Pet ? Visibility.Visible : Visibility.Collapsed;
        Pet.Visibility = pet;
        PetMedia.Visibility = pet;
        // Rahatsız Etmeyin'de yalnız kapalı adadaki civciv uyur; ada açılınca her zaman gezer.
        Pet.Still = _settings.DoNotDisturb;
        PetMedia.Still = _settings.DoNotDisturb;
        double size = IslandLook.Scale(_settings.IslandSize), radius = IslandLook.Radius(_settings.IslandCorners);
        if (size == _size && radius == _maxRadius) return;
        (_size, _maxRadius) = (size, radius);
        RootCanvas.LayoutTransform = size == 1 ? Transform.Identity : new ScaleTransform(size, size);
        (Width, Height) = (_baseWidth * size, _baseHeight * size);
        PositionWindow();
    }

    void ApplyRims()
    {
        ShapeRim.Stroke = _rimAccent switch
        {
            RimAccent.Orange => _settings.LightGlass ? _waitingRimLight : _waitingRimDark,
            RimAccent.Green => _settings.LightGlass ? ResetRimLight : ResetRimDark,
            _ => GlassPaint.Rim(_settings) ?? _normalRimBrush,
        };
    }

    /// <summary>Şeffaf cam: kapalı ada şeffaf kalır, büyüdükçe arkasına koyu zemin gelir; yoksa açılan sayfa okunmuyor.</summary>
    void ApplyClearBacking()
    {
        if (GlassPaint.IsClear(_settings)) ShapeFill.Fill = GlassPaint.ClearBacking((_curH - IslandLayout.NoticeHeight) / 60);
    }

    void ApplyTextShadow()
    {
        var shadow = GlassPaint.TextShadow(_settings);
        // Video küçük resmi DWM tarafından çizilir; efekt videoya değmesin, yalnızca alt şeritte kalsın.
        bool video = _shownPanel == VideoPanel;
        RootCanvas.Effect = shadow;
        Body.Effect = video ? null : shadow;
        VideoStrip.Effect = video ? shadow : null;
    }

    // ---------- Durum güncelleme ----------

    /// <summary>Servisler durum makinesini değiştirdikten sonra çağırır.</summary>
    public void Refresh()
    {
        var now = DateTime.UtcNow;
        if (_away) _hovered = false;
        Machine.HoldNotice(_hovered, now);
        var v = Machine.Current(now);
        // Oyunda ve ada kapalıyken yalnızca kullanıcının kendi kurduğu süre ve hatırlatma görünür.
        bool away = (_gaming || !_settings.Island) && v.Kind is not (IslandViewKind.Timer or IslandViewKind.Reminder);
        if (away != _away)
        {
            _away = away;
            if (away)
            {
                if (_sawSessions)
                {
                    _sawSessions = false;
                    Machine.Sessions.MarkSeen(now);
                }
                _videoThumbnail?.Hide();
                _hovered = false;
                Machine.HoldNotice(false, now);
                EndEdit(returnFocus: false);
                foreach (var page in _views.Values.OfType<Notch.INotchPage>()) page.Active = false;
                SetDiscSpin(false);
                UpdateRoam();
                Hide();
            }
            else Show(); // ShowActivated kapalı: oyunun odağını almaz
        }
        if (away) return;
        bool hovered = _hovered && _pages.Length > 0;
        bool open = IslandLayout.IsPanelOpen(v.Kind, hovered);
        if (open && !_panelOpen)
        {
            ExpandTabs(false, animate: false);
            View<Notch.SessionList>()?.ShowList();
            // Yapay zekâ sayfası her açılışta kalan limitlerle başlar.
            (_aiSessions, _aiPeriod) = (false, null);
            SetPage(IslandLayout.PageFor(v.Kind, _page, _pages), 0);
        }
        bool sessionsVisible = open && _page == IslandPage.Ai && _aiSessions;
        if (sessionsVisible) _sawSessions = true;
        else if (_sawSessions)
        {
            _sawSessions = false;
            Machine.Sessions.MarkSeen(now);
            v = Machine.Current(now);
        }
        // İçeri çekilmiş görünüm: fare üstünde değilse söz ya da şarkı adı kalır, yoksa pil ve saat görünür.
        if (v.Tucked && !_hovered) v = IslandLayout.Tuck(v, Machine.Media, LyricsReady);
        else if (!v.Tucked && v.Kind == IslandViewKind.Media && LyricsReady) v = v with { Lyrics = true };
        bool kindChanged = v.Kind != _view.Kind && !(open && _panelOpen);
        _view = v;
        _panelOpen = open;
        if (!open) EndEdit(returnFocus: true);

        bool panelLyrics = open && _page == IslandPage.Media && _lyrics != null;
        double pagesHeight = IslandLayout.PanelHeight + (panelLyrics ? IslandLayout.LyricsHeight : 0);
        if (PagesPanel.Height != pagesHeight)
        {
            PagesPanel.Height = pagesHeight;
            PageRow.Height = new GridLength(128 + (panelLyrics ? IslandLayout.LyricsHeight : 0));
        }

        ApplyView(v, now, kindChanged);
        UpdateRoam();
        double noticeHeight = v.Kind == IslandViewKind.Notice ? _measuredNoticeHeight : IslandLayout.NoticeHeight;
        bool layoutHover = v.Kind == IslandViewKind.Notice ? _hovered : hovered;
        var (w, h) = IslandLayout.SizeFor(v, layoutHover, _fullscreen, _settings.Pet, noticeHeight, panelLyrics, _settings.VideoScale);
        if (v.Kind == IslandViewKind.Video) FitWindow(IslandLayout.VideoWindow);
        SetTarget(w, h);
        if (!_animating && v.Kind != IslandViewKind.Video) FitWindow((BaseWidth, BaseHeight));
        UpdateVideoThumbnail();
    }

    /// <summary>Bu ekranda önde tam ekran bir uygulama var: boştaki çentik ince çizgiye iner.</summary>
    internal void SetFullscreen(bool fullscreen)
    {
        if (fullscreen == _fullscreen) return;
        _fullscreen = fullscreen;
        Refresh();
    }

    bool _gaming, _away;

    /// <summary>Oyun önde: ada gizlenir.</summary>
    internal void SetGaming(bool gaming)
    {
        if (gaming == _gaming) return;
        _gaming = gaming;
        Refresh();
    }

    // ---------- Sayfalı panel ----------

    /// <summary>Kullanıcının çıkarmadığı sayfalar; ada kapalıysa boş.</summary>
    IslandPage[] _pages = [];
    /// <summary>Şimdiye kadar açılmış sayfalar. Hiç açılmayan ya da çıkarılmış sayfa kurulmaz, bellek kullanmaz.</summary>
    readonly Dictionary<Type, UserControl> _views = new();

    internal Services.CalendarService? Calendar { get; set; }
    internal Services.WeatherService? Weather { get; set; }

    T? View<T>() where T : UserControl => _views.GetValueOrDefault(typeof(T)) as T;

    Type ViewFor(IslandPage page) => page switch
    {
        IslandPage.Media => typeof(Notch.MediaPage),
        IslandPage.Ai => _aiSessions ? typeof(Notch.SessionList) : typeof(Notch.AiPage),
        IslandPage.Controls => typeof(Notch.ControlPage),
        IslandPage.Sound => typeof(Notch.SoundPage),
        IslandPage.Shelf => typeof(Notch.ShelfPage),
        IslandPage.Clipboard => typeof(Notch.ClipboardPage),
        IslandPage.Notes => typeof(Notch.NotesPage),
        IslandPage.Calendar => typeof(Notch.CalendarPage),
        IslandPage.World => typeof(Notch.WorldPage),
        _ => typeof(Notch.TimerPage),
    };

    UserControl Build(Type type)
    {
        var view = (UserControl)Activator.CreateInstance(type)!;
        switch (view)
        {
            case Notch.MediaPage media:
                media.PlayPauseRequested += () => PlayPauseRequested?.Invoke();
                media.NextRequested += () => NextRequested?.Invoke();
                media.PreviousRequested += () => PreviousRequested?.Invoke();
                media.SeekRequested += position => SeekRequested?.Invoke(position);
                media.ReadTimeline = () => ReadTimeline?.Invoke();
                media.SetArtwork(Artwork);
                break;
            case Notch.ControlPage controls:
                controls.DoNotDisturbRequested += Dock.DockFlyout.SetDoNotDisturb;
                controls.SnipRequested += () =>
                {
                    // Açık panel görüntüde çıkmasın.
                    _hovered = false;
                    Refresh();
                    SnipRequested?.Invoke();
                };
                break;
            case Notch.AiPage ai: ai.Activated += status => AiActivated?.Invoke(status); break;
            case Notch.SessionList sessions: sessions.Activated += session => SessionActivated?.Invoke(session); break;
            case Notch.ShelfPage shelf: shelf.Shelf = Shelf; break;
            case Notch.ClipboardPage clipboard: clipboard.History = Clipboard; break;
            case Notch.NotesPage notes: notes.Notes = Notes; break;
            case Notch.CalendarPage calendar when Calendar != null: calendar.Calendar = Calendar; break;
            case Notch.WorldPage world:
                if (Weather != null) world.Weather = Weather;
                world.Clocks = new ClockList(ClockList.DefaultPath);
                break;
            case Notch.TimerPage timer:
                timer.Timer = Machine.Timer;
                timer.Changed += Refresh;
                break;
        }
        _views[type] = view;
        PageHost.Children.Add(view);
        return view;
    }

    void ApplyPages()
    {
        IslandPage[] pages = _settings.Island ? BarItems.VisiblePages(_settings).ToArray() : [];
        if (pages.SequenceEqual(_pages)) return;
        _pages = pages;
        // Sayfası olmayan süre durdurulamazdı.
        if (!pages.Contains(IslandPage.Timer)) Machine.Timer.Stop();
        if (!pages.Contains(IslandPage.Shelf)) View<Notch.ShelfPage>()?.StopReceiving();
        ExpandTabs(_tabsExpanded, animate: false);
        if (_panelOpen && pages.Length > 0 && !pages.Contains(_page)) SetPage(pages[0], 0);
    }

    /// <param name="direction">Kayma yönü: 1 sağdan, -1 soldan, 0 animasyonsuz.</param>
    void SetPage(IslandPage page, int direction)
    {
        _page = page;
        var shown = _views.GetValueOrDefault(ViewFor(page)) ?? Build(ViewFor(page));
        foreach (var view in _views.Values) view.Visibility = view == shown ? Visibility.Visible : Visibility.Collapsed;
        PageTitle.Text = Lang.T(BarItems.Pages[(int)page].Name);
        PeriodTabs.Visibility = page == IslandPage.Ai ? Visibility.Visible : Visibility.Collapsed;
        PanelDate.Visibility = page == IslandPage.Ai ? Visibility.Collapsed : Visibility.Visible;
        MarkTabs();
        if (direction == 0) return;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var time = TimeSpan.FromMilliseconds(220);
        PageSlide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(36 * direction, 0, time) { EasingFunction = ease });
        PageHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, time) { EasingFunction = ease });
    }

    void GoToPage(IslandPage page)
    {
        if (page == _page) return;
        EndEdit(returnFocus: true);
        SetPage(page, page > _page ? 1 : -1);
        // Seçilen sayfa, fare ayrılınca çentikte hangisinin önde kalacağını da belirler.
        if (page == IslandPage.Media) Machine.BringMediaToFront(DateTime.UtcNow);
        else if (page == IslandPage.Ai) Machine.BringAiToFront(DateTime.UtcNow);
        Refresh();
    }

    void PageTab_Click(object sender, RoutedEventArgs e) => GoToPage((IslandPage)PageTabs.Children.IndexOf((UIElement)sender));

    /// <summary>Yapay zekâ sayfasında gösterilen dönem; null ise kalan limitler.</summary>
    UsagePeriod? _aiPeriod;
    /// <summary>Yapay zekâ sayfasında limitlerin yerine oturum listesi açık.</summary>
    bool _aiSessions;

    bool _tabsExpanded;

    void MoreTabs_Click(object sender, RoutedEventArgs e) => ExpandTabs(!_tabsExpanded, animate: true);

    /// <summary>İlk üçün dışındaki simgeleri açar ya da kapatır. Panel her açılışta kapalı başlar.</summary>
    void ExpandTabs(bool expanded, bool animate)
    {
        _tabsExpanded = expanded;
        MoreTabs.Content = expanded ? "\uE76B" : "\uE76C";
        MoreTabs.ToolTip = expanded ? Lang.T("Daha az göster") : Lang.T("Diğer sayfalar");
        var time = TimeSpan.FromMilliseconds(animate ? 180 : 0);
        int main = IslandLayout.MainPages(_pages.Length);
        MoreTabs.Visibility = _pages.Length > main ? Visibility.Visible : Visibility.Collapsed;
        for (int i = 0; i < PageTabs.Children.Count - 1; i++)
        {
            int place = Array.IndexOf(_pages, (IslandPage)i);
            PageTabs.Children[i].Visibility = place < 0 ? Visibility.Collapsed : Visibility.Visible;
            PageTabs.Children[i].BeginAnimation(WidthProperty,
                new DoubleAnimation(expanded || place < main ? 36 : 0, time) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }
        MarkTabs();
        UpdateRoam();
    }

    (double Height, double Tabs)? _roamState;

    double PageTabsWidth()
    {
        int main = IslandLayout.MainPages(_pages.Length);
        int visible = _tabsExpanded ? _pages.Length : main;
        if (_pages.Length > main) visible++;
        return visible * 36;
    }

    void UpdateRoam()
    {
        if (!_panelOpen || !_settings.Pet || _away)
        {
            if (_roamState != null)
            {
                _roamState = null;
                Roam.Stop();
            }
            return;
        }
        var state = (PagesPanel.Height, Tabs: PageTabsWidth());
        if (_roamState is not { } current)
        {
            _roamState = state;
            Roam.Start(440, state.Height, state.Tabs);
        }
        else if (current != state)
        {
            _roamState = state;
            Roam.Resize(440, state.Height, state.Tabs);
        }
    }

    /// <summary>Açık sayfanın simgesini, o gizliyse oku parlatır.</summary>
    void MarkTabs()
    {
        for (int i = 0; i < PageTabs.Children.Count - 1; i++)
            PageTabs.Children[i].Opacity = i == (int)_page ? 1 : 0.4;
        MoreTabs.Opacity = !_tabsExpanded && Array.IndexOf(_pages, _page) >= IslandLayout.MainPages(_pages.Length) ? 1 : 0.4;
    }

    void PeriodTab_Click(object sender, RoutedEventArgs e)
    {
        int index = PeriodTabs.Children.IndexOf((UIElement)sender);
        _aiSessions = index == 0;
        if (!_aiSessions) _aiPeriod = index == 1 ? null : (UsagePeriod)(index - 2);
        View<Notch.SessionList>()?.ShowList();
        SetPage(IslandPage.Ai, 0);
        Refresh();
    }

    void Pages_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        GoToPage(IslandLayout.StepPage(_page, -Math.Sign(e.Delta), _tabsExpanded, _pages));
    }

    void UpdatePages(IslandView v, DateTime now)
    {
        var shown = _panelOpen ? _views.GetValueOrDefault(ViewFor(_page)) : null;
        foreach (var view in _views.Values)
            if (view is Notch.INotchPage page) page.Active = view == shown;
        if (!_panelOpen) return;
        var local = now.ToLocalTime();
        PanelClock.Text = local.ToString("HH:mm");
        PanelDate.Text = local.ToString(Lang.English ? "dddd d MMMM" : "d MMMM dddd", Lang.Culture);
        int selected = _aiSessions ? 0 : _aiPeriod is { } p ? (int)p + 2 : 1;
        for (int i = 0; i < PeriodTabs.Children.Count; i++) PeriodTabs.Children[i].Opacity = i == selected ? 1 : 0.45;
        switch (shown)
        {
            case Notch.TimerPage timer: timer.Update(now); break;
            case Notch.MediaPage media: media.Update(Machine.Media); break;
            case Notch.SessionList sessions: sessions.Update(Machine.Sessions.List(), now); break;
            case Notch.AiPage ai:
                ai.Update(Machine.AiStatuses(now), v.Limits ?? Array.Empty<SourceLimits>(), v.Usage ?? Array.Empty<SourceUsage>(),
                    _aiPeriod, _settings.LightGlass, now, source => Machine.Forecast(source, now));
                break;
        }
    }

    void UpdateIdle(IslandView v, DateTime now)
    {
        bool playing = v.Media is { IsPlaying: true };
        IdleDisc.Visibility = playing ? Visibility.Visible : Visibility.Collapsed;
        IdleTimer.Text = v.TimerText ?? "";
        IdleTimer.Opacity = Machine.Timer.Paused ? 0.5 : 1;
        IdleCountdown.Visibility = v.Countdown == null ? Visibility.Collapsed : Visibility.Visible;
        if (v.Countdown != null)
        {
            IdleCountdownName.Text = v.Countdown.Name;
            IdleCountdownLeft.Text = " · " + v.Countdown.Left;
            IdleCountdown.Opacity = v.Countdown.Soon ? 1 : 0.75;
            IdleCountdownName.Foreground = IdleCountdownLeft.Foreground = v.Countdown.Soon ? WaitingBrush : Foreground;
        }
        IdleCapture.Visibility = v.Capture != null ? Visibility.Visible : Visibility.Collapsed;
        MicDot.Visibility = v.Capture?.Microphone.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        CameraDot.Visibility = v.Capture?.Camera.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        IdleDownload.Visibility = v.Download != null ? Visibility.Visible : Visibility.Collapsed;
        if (v.Download != null) IdleDownloadText.Text = DownloadTracker.SizeText(v.Download.Bytes);
        bool hasWork = v.Work?.Progress != null;
        // Civciv, iş yazısı varken onunla saatin arasında durur.
        DockPanel.SetDock(Pet, hasWork ? System.Windows.Controls.Dock.Right : System.Windows.Controls.Dock.Left);
        Pet.Margin = hasWork ? new Thickness(4, 0, 6, 0) : new Thickness(10, 0, -4, 0);
        if (v.Work is { Progress: { } progress } work)
        {
            var brush = SourceIcons.BrushFor(work.Source);
            bool compact = v.TimerText != null || v.Countdown != null || v.Download != null;
            IdleWork.Visibility = Visibility.Visible;
            if (progress.Count is { } count)
            {
                IdleWorkCount.Text = count;
                IdleWorkCount.Foreground = brush;
                IdleWorkCount.Visibility = Visibility.Visible;
                IdleWorkDot.Visibility = Visibility.Collapsed;
            }
            else
            {
                IdleWorkDot.Fill = brush;
                IdleWorkDot.Visibility = Visibility.Visible;
                IdleWorkCount.Visibility = Visibility.Collapsed;
            }
            IdleWorkText.Text = compact ? "" : progress.CurrentText;
            IdleWorkText.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            string? elapsed = compact ? null : Notch.SessionList.FormatElapsed(progress.StartedAt, now);
            IdleWorkElapsed.Text = elapsed ?? "";
            IdleWorkElapsed.Visibility = elapsed != null ? Visibility.Visible : Visibility.Collapsed;
        }
        else IdleWork.Visibility = Visibility.Collapsed;
        bool extras = playing || hasWork || v.TimerText != null || v.Countdown != null || v.Capture != null || v.Download != null || _settings.Pet;
        IdleExtras.Visibility = v.TimerText != null || v.Countdown != null || v.Capture != null || v.Download != null ? Visibility.Visible : Visibility.Collapsed;
        IdleClock.Text = now.ToLocalTime().ToString("HH:mm");
        if (hasWork != _idleWork) Pet.GoHome();
        if (now - _batteryReadAt < TimeSpan.FromSeconds(5) && extras == _idleExtras && hasWork == _idleWork) return;
        _batteryReadAt = now;
        _idleExtras = extras;
        _idleWork = hasWork;
        if (hasWork)
        {
            IdleBattery.Visibility = Visibility.Collapsed;
            DockPanel.SetDock(IdleClock, System.Windows.Controls.Dock.Right);
            IdleClock.HorizontalAlignment = HorizontalAlignment.Right;
            IdleClock.Height = double.NaN;
            return;
        }
        var power = System.Windows.Forms.SystemInformation.PowerStatus;
        bool hasBattery = !power.BatteryChargeStatus.HasFlag(System.Windows.Forms.BatteryChargeStatus.NoSystemBattery)
                          && power.BatteryLifePercent <= 1;
        IdleBattery.Visibility = hasBattery ? Visibility.Visible : Visibility.Collapsed;
        DockPanel.SetDock(IdleClock, hasBattery || extras ? System.Windows.Controls.Dock.Right : System.Windows.Controls.Dock.Top);
        IdleClock.HorizontalAlignment = hasBattery || extras ? HorizontalAlignment.Right : HorizontalAlignment.Center;
        IdleClock.Height = hasBattery || extras ? double.NaN : 24;
        if (!hasBattery) return;
        bool charging = power.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online;
        double level = power.BatteryLifePercent;
        IdleBatteryText.Text = Lang.Percent(level * 100);
        IdleBatteryArc.Data = LimitRing.BuildArcGeometry(14, 2, level);
        IdleBatteryArc.Stroke = charging ? DoneBrush : level <= 0.2 ? ErrorBrush : Foreground;
        IdleBolt.Foreground = DoneBrush;
        IdleBolt.Visibility = charging ? Visibility.Visible : Visibility.Collapsed;
    }

    void OnTick()
    {
        var due = Notes.TakeDue(DateTime.UtcNow);
        foreach (var note in due) Machine.Remind(note);
        if (due.Count > 0) System.Media.SystemSounds.Exclamation.Play();
        // Süresi dolan ses/pil/yapay zeka görünümleri için yeniden değerlendir.
        Refresh();
    }

    void ApplyView(IslandView v, DateTime now, bool kindChanged)
    {
        FrameworkElement? panel = null;
        RimAccent mainAccent = RimAccent.Normal;
        UpdatePages(v, now);
        switch (v.Kind)
        {
            case IslandViewKind.Idle:
                UpdateIdle(v, now);
                panel = _fullscreen ? null : IdlePanel;
                break;

            case IslandViewKind.Media:
                var m = v.Media!;
                MediaTitleSmall.Text = string.IsNullOrWhiteSpace(m.Title) ? Lang.T("Bilinmeyen parça") : m.Title;
                MediaTitleSmall.Visibility = v.Lyrics ? Visibility.Collapsed : Visibility.Visible;
                LyricBox.Visibility = v.Lyrics ? Visibility.Visible : Visibility.Collapsed;
                if (!v.Lyrics) StopLyricAnimation();
                SetEqualizer(m.IsPlaying && !_hovered);
                panel = MediaCompact;
                break;

            case IslandViewKind.Ai:
                var ai = v.Ai!;
                bool running = ai.State == AiState.Running;
                bool waiting = ai.State == AiState.Waiting;
                if (waiting) mainAccent = RimAccent.Orange;
                AiText.Text = !string.IsNullOrWhiteSpace(ai.Text) ? ai.Text : ai.State switch
                {
                    AiState.Running => Lang.F("{0} çalışıyor", ai.Source),
                    AiState.Waiting => Lang.F("{0} onay bekliyor", ai.Source),
                    AiState.Done => Lang.F("{0} bitti", ai.Source),
                    _ => Lang.F("{0}: hata", ai.Source),
                };
                AiTokens.Text = ai.Tokens is long t ? TokenFormatter.Format(t) + " " + Lang.T("token") : "";

                var aiLimit = v.Limits?.FirstOrDefault(l =>
                    l.Primary != null && string.Equals(l.Source, ai.Source, StringComparison.OrdinalIgnoreCase));
                if (aiLimit is { Primary: { } primary })
                {
                    string summary = LimitFormatter.Summary(aiLimit, now);
                    AiLimitRing.Update(aiLimit.Source, primary.UsedPercent, _settings.LightGlass, showIcon: false);
                    AiLimitRing.ToolTip = summary;
                    AiLimitRing.Margin = new Thickness(0, 0, string.IsNullOrEmpty(AiTokens.Text) ? 0 : 6, 0);
                    AiLimitRing.Visibility = Visibility.Visible;
                }
                else
                {
                    AiLimitRing.Visibility = Visibility.Collapsed;
                    AiLimitRing.ToolTip = null;
                }

                AiSpinner.Stroke = SourceIcons.BrushFor(ai.Source);
                AiSpinner.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
                AiIcon.Visibility = running ? Visibility.Collapsed : Visibility.Visible;
                AiIcon.Text = ai.State switch
                {
                    AiState.Waiting => "\uE7BA",
                    AiState.Done => "\uE73E",
                    _ => "\uE783",
                };
                AiIcon.Foreground = ai.State switch
                {
                    AiState.Waiting => WaitingBrush,
                    AiState.Done => DoneBrush,
                    _ => ErrorBrush,
                };
                SetSpinner(running && !_panelOpen);
                SetAiPulse(waiting);
                panel = AiPanel;
                break;

            case IslandViewKind.Level:
                LevelIcon.Text = v.Level switch
                {
                    LevelKind.Brightness => "\uE706",
                    LevelKind.Seek => "\uE768",
                    _ => v.Value <= 0 ? "\uE74F" : "\uE767",
                };
                string levelText = v.LevelText ?? Lang.Percent(v.Value * 100);
                LevelText.Text = levelText;
                if (v.Level == LevelKind.Seek && levelText.Length > 5) LevelText.FontSize = 10.5;
                else LevelText.ClearValue(TextBlock.FontSizeProperty);
                double trackWidth = 300 - 16 - 26 - 44 - 20;
                LevelFill.Width = trackWidth * v.Value;
                panel = LevelPanel;
                break;

            case IslandViewKind.Battery:
                int pct = (int)v.Value;
                BatteryIcon.Text = v.Charging ? "\uEA93" : "\uE83F";
                BatteryIcon.Foreground = new SolidColorBrush(v.Charging ? Color.FromRgb(0x6E, 0xE7, 0x9C) : pct <= 20 ? Color.FromRgb(0xFF, 0x7A, 0x7A) : (Color)((SolidColorBrush)Foreground).Color);
                BatteryText.Text = Lang.Percent(pct) + " · " + (v.Charging ? Lang.T("Şarj oluyor") : Lang.T("Şarj çıkarıldı"));
                panel = BatteryPanel;
                break;

            case IslandViewKind.Timer:
                TimerAlertText.Text = v.TimerAlert;
                panel = TimerPanel;
                break;

            case IslandViewKind.Reminder:
                ReminderText.Text = v.Reminder;
                ReminderPanel.ToolTip = v.Reminder + " · " + Lang.T("Kapatmak için tıkla");
                mainAccent = RimAccent.Orange;
                panel = ReminderPanel;
                break;

            case IslandViewKind.Notice:
                ApplyNoticeView(v.Notice!);
                panel = NoticePanel;
                break;

            case IslandViewKind.Device:
                var device = v.Device!;
                DeviceName.Text = device.Name;
                DeviceIcon.Text = DeviceGlyph(device.Category);
                DeviceState.Text = Lang.T(device.Low ? "Pil azaldı" : "Bağlandı");
                DeviceState.Visibility = device.Low || device.Battery == null ? Visibility.Visible : Visibility.Collapsed;
                DeviceBattery.Visibility = device.Battery != null ? Visibility.Visible : Visibility.Collapsed;
                if (device.Battery is { } charge)
                {
                    DeviceBatteryText.Text = Lang.Percent(charge);
                    DeviceBatteryArc.Data = LimitRing.BuildArcGeometry(16, 2.2, charge / 100.0);
                    DeviceBatteryArc.Stroke = charge <= 20 ? ErrorBrush : DoneBrush;
                }
                panel = DevicePanel;
                break;

            case IslandViewKind.Update:
                UpdateText.Text = Lang.F("GlassIsland {0} çıktı", v.Update!.Version);
                panel = UpdatePanel;
                break;

            case IslandViewKind.Download:
                var download = v.DownloadCard!;
                DownloadIcon.Text = download.Done ? "\uE73E" : "\uE896";
                if (download.Done) DownloadIcon.Foreground = DoneBrush;
                else DownloadIcon.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
                DownloadName.Text = download.Name;
                DownloadSize.Text = DownloadTracker.SizeText(download.Bytes)
                    + (!download.Done && download.BytesPerSecond > 0 ? " · " + DownloadTracker.SizeText(download.BytesPerSecond) + Lang.T("/sn") : "");
                DownloadPanel.ToolTip = download.Done ? Lang.T("Klasörde göster") : download.Name;
                panel = DownloadPanel;
                break;

            case IslandViewKind.Video:
                var video = v.Video!;
                var (vw, vh) = IslandLayout.VideoSize(video.Aspect, _settings.VideoScale);
                VideoFrame.Width = vw;
                VideoFrame.Height = vh;
                VideoStrip.Width = Math.Max(vw, 200);
                VideoCaption.Text = v.Ai is { State: AiState.Waiting } waitingAi
                    ? Lang.F("{0} onay bekliyor", waitingAi.Source)
                    : video.Title;
                if (v.Ai is { State: AiState.Waiting }) mainAccent = RimAccent.Orange;
                panel = VideoPanel;
                break;

            case IslandViewKind.Permission:
                Machine.Permissions.MarkShown(v.Permission!, now);
                bool canAnswer = Machine.Permissions.CanAnswer(v.Permission!, now);
                if (v.Permission!.Request.Questions != null) QuestionPage.Update(v.Permission, Machine.Permissions.Count, canAnswer);
                else PermissionPage.Update(v.Permission, Machine.Permissions.Count, canAnswer);
                mainAccent = RimAccent.Orange;
                panel = v.Permission.Request.Questions != null ? QuestionPage : PermissionPage;
                break;

            case IslandViewKind.LimitAlert:
                if (v.LimitAlert is { } alert)
                {
                    bool isLow = alert.Kind == LimitAlertKind.Low;
                    LimitAlertIcon.Text = isLow ? "\uE7BA" : "\uE72C";
                    LimitAlertIcon.Foreground = isLow
                        ? (_settings.LightGlass ? AlertLowLightBrush : WaitingBrush)
                        : (_settings.LightGlass ? AlertResetLightBrush : DoneBrush);
                    LimitAlertText.Text = alert.Message;
                    LimitAlertPanel.ToolTip = alert.Message + " · " + Lang.T("Kapatmak için tıkla");
                    mainAccent = isLow ? RimAccent.Orange : RimAccent.Green;
                    panel = LimitAlertPanel;
                }
                break;
        }

        if (v.Kind != IslandViewKind.Ai)
        {
            SetSpinner(false);
            SetAiPulse(false);
        }
        if (v.Kind != IslandViewKind.Media)
        {
            SetEqualizer(false);
            StopLyricAnimation();
        }
        if (_panelOpen) panel = PagesPanel;
        Island.Cursor = v.Kind is IslandViewKind.Video or IslandViewKind.LimitAlert or IslandViewKind.Reminder or IslandViewKind.Notice or IslandViewKind.Update
            || v.DownloadCard is { Done: true } ? Cursors.Hand : null;

        bool bubbleWaiting = ApplySecondary(v.Secondary, v.Work, !_panelOpen);
        Bubble.Visibility = v.Secondary != null && !_panelOpen ? Visibility.Visible : Visibility.Collapsed;
        bool markShown = ApplyMark(v);
        AiPanel.Margin = new Thickness(0, 0, v.Secondary != null ? IslandLayout.SecondaryWidth : 0, 0);
        MediaCompact.Margin = new Thickness(0, 0, v.Secondary != null ? IslandLayout.SecondaryWidth : markShown ? 12 : 0, 0);
        IdlePanel.Margin = new Thickness(6, 0, markShown ? 18 : 6, 0);
        bool discShown = v.Kind == IslandViewKind.Media
            || (v.Kind == IslandViewKind.Idle && !_fullscreen)
            || v.Secondary?.Media != null;
        SetDiscSpin(Machine.Media is { IsPlaying: true } && !_panelOpen && discShown);
        RimAccent effectiveRim = mainAccent != RimAccent.Normal
            ? mainAccent
            : bubbleWaiting ? RimAccent.Orange : RimAccent.Normal;
        if (effectiveRim != _rimAccent)
        {
            _rimAccent = effectiveRim;
            ApplyRims();
        }

        if (panel != _shownPanel || kindChanged) ShowPanel(panel);
        UpdateLyrics();
    }

    /// <summary>Her yenilemede (200 ms) çağrılır; yazı yalnızca satır değişince değişir.</summary>
    void UpdateLyrics()
    {
        string? mediaTitle = Machine.Media?.Title;
        string title = string.IsNullOrWhiteSpace(mediaTitle) ? Lang.T("Bilinmeyen parça") : mediaTitle;
        if (_lyrics == null)
        {
            View<Notch.MediaPage>()?.SetLyric(null, "");
            if (_view.Kind == IslandViewKind.Media && _view.Lyrics && !_panelOpen) SetCompactLyric(title);
            return;
        }
        string closed, current, next;
        if (ReadTimeline?.Invoke() is { } timeline)
        {
            var position = timeline.Position + TimeSpan.FromMilliseconds(150);
            int i = Lyrics.IndexAt(_lyrics, position);
            string? line = i >= 0 && i < _lyrics.Count ? _lyrics[i].Text : null;
            bool empty = string.IsNullOrWhiteSpace(line);
            closed = empty ? title : line!;
            current = empty ? "♪" : line!;
            next = "";
            for (int j = Math.Max(0, i + 1); j < _lyrics.Count; j++)
            {
                if (!string.IsNullOrWhiteSpace(_lyrics[j].Text))
                {
                    next = _lyrics[j].Text;
                    break;
                }
            }
        }
        else
        {
            closed = title;
            current = title;
            next = "";
        }

        if (_view.Kind == IslandViewKind.Media && _view.Lyrics && !_panelOpen)
            SetCompactLyric(closed);
        if (_panelOpen && _page == IslandPage.Media)
            View<Notch.MediaPage>()?.SetLyric(current, next);
    }

    void SetCompactLyric(string text)
    {
        if (LyricText.Text == text) return;
        LyricText.Text = text;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var time = TimeSpan.FromMilliseconds(180);
        LyricBox.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, time) { EasingFunction = ease });
        LyricSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(6, 0, time) { EasingFunction = ease });
    }

    void StopLyricAnimation()
    {
        LyricBox.BeginAnimation(OpacityProperty, null);
        LyricSlide.BeginAnimation(TranslateTransform.YProperty, null);
    }

    /// <summary>Windows'un aygıt türüne göre simge.</summary>
    static string DeviceGlyph(string category) => category switch
    {
        _ when category.Contains("Headset") || category.Contains("Headphone") => "\uE7F6",
        _ when category.Contains("Audio") => "\uE7F5",
        "Input.Mouse" => "\uE962",
        "Input.Keyboard" => "\uE92E",
        "Input.Gaming" => "\uE7FC",
        _ when category.StartsWith("Communication.Phone") => "\uE8EA",
        _ => "\uE702",
    };

    bool ApplyMark(IslandView v)
    {
        bool show = !_panelOpen && !_fullscreen && v.Mark != AiMark.None
            && (v.Kind == IslandViewKind.Idle || (v.Kind == IslandViewKind.Media && v.Secondary == null));
        FinishedMarkHost.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show) FinishedMarkHost.Height = v.Kind == IslandViewKind.Media ? 40 : 32;
        if (v.Mark != _mark)
        {
            _mark = v.Mark;
            if (v.Mark == AiMark.Seen)
            {
                FinishedMark.Fill = DoneBrush;
                FinishedMark.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromSeconds(2.5)));
            }
            else
            {
                FinishedMark.BeginAnimation(OpacityProperty, null);
                FinishedMark.Opacity = 1;
                FinishedMark.Fill = UnseenBrush;
            }
        }
        string? tip = v.Mark == AiMark.Unseen ? Lang.T("Biten iş var") : null;
        if (!Equals(FinishedMark.ToolTip, tip)) FinishedMark.ToolTip = tip;
        return show;
    }

    bool ApplySecondary(IslandSecondary? secondary, AiSession? work, bool visible)
    {
        if (!visible || secondary == null)
        {
            SetBubbleSpinner(false);
            SetBubblePulse(false);
            return false;
        }

        if (secondary.Ai is { } ai)
        {
            bool running = ai.State == AiState.Running;
            bool waiting = ai.State == AiState.Waiting;
            string? count = running && work is { Progress.Count: { } c }
                && string.Equals(work.Source, ai.Source, StringComparison.OrdinalIgnoreCase) ? c : null;
            var brush = SourceIcons.BrushFor(ai.Source);
            BubbleMedia.Visibility = Visibility.Collapsed;
            BubbleAi.Visibility = Visibility.Visible;
            BubbleAiSpinner.Stroke = brush;
            BubbleAiSpinner.Visibility = running && count == null ? Visibility.Visible : Visibility.Collapsed;
            BubbleAiCount.Text = count ?? "";
            BubbleAiCount.Foreground = brush;
            BubbleAiCount.Visibility = count != null ? Visibility.Visible : Visibility.Collapsed;
            BubbleAiIcon.Visibility = waiting ? Visibility.Visible : Visibility.Collapsed;
            SetBubbleSpinner(running && count == null);
            SetBubblePulse(waiting);
            return waiting;
        }

        if (secondary.Media != null)
        {
            BubbleAi.Visibility = Visibility.Collapsed;
            BubbleMedia.Visibility = Visibility.Visible;
            SetBubbleSpinner(false);
            SetBubblePulse(false);
            return false;
        }

        return false;
    }

    void ShowPanel(FrameworkElement? panel)
    {
        for (int i = 0; i < _panels.Length; i++)
        {
            var p = _panels[i];
            if (p == panel) continue;
            p.BeginAnimation(OpacityProperty, null);
            p.Visibility = Visibility.Collapsed;
        }
        _shownPanel = panel;
        ApplyTextShadow();
        if (panel != VideoPanel) _videoThumbnail?.Hide();
        if (panel == null) return;
        // BeginTime dolana kadar temel değer geçerli: 1 kalırsa içerik bir an görünüp kayboluyor, sonra yeniden beliriyor.
        panel.Opacity = 0;
        panel.Visibility = Visibility.Visible;
        panel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220))
        {
            BeginTime = TimeSpan.FromMilliseconds(60),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
    }

    public void SetArtwork(BitmapSource? image)
    {
        Artwork = image;
        Brush? brush = image == null ? null : new ImageBrush(image) { Stretch = Stretch.UniformToFill };
        if (brush is { CanFreeze: true }) brush.Freeze();
        IdleDisc.Art = brush;
        CompactDisc.Art = brush;
        BubbleDisc.Art = brush;
        View<Notch.MediaPage>()?.SetArtwork(image);
    }

    // ---------- Küçük animasyonlar (yalnızca görünürken çalışır) ----------

    bool _spinning, _eqRunning, _discSpinning, _aiPulsing, _bubbleSpinning, _bubblePulsing;

    // Hepsi tek zamanlayıcıyla saniyede ~20 kez birlikte ilerler. Ayrı animasyonlar ekranı ayrı ayrı yeniletip işlemci harcıyordu.
    readonly DispatcherTimer _beat = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(40) };
    readonly System.Diagnostics.Stopwatch _beatClock = System.Diagnostics.Stopwatch.StartNew();
    static readonly double[] EqPeriods = { 0.42, 0.55, 0.36, 0.48 };
    double _discOffset;

    double DiscAngle => _beatClock.Elapsed.TotalSeconds * 60;

    void Beat()
    {
        double t = _beatClock.Elapsed.TotalSeconds;
        if (_discSpinning) _discSpin.Angle = (_discOffset + DiscAngle) % 360;
        if (_spinning) SpinnerRotate.Angle = t * 360 % 360;
        if (_bubbleSpinning) BubbleSpinnerRotate.Angle = t * 360 % 360;
        if (_aiPulsing) AiIcon.Opacity = 1 - 0.55 * Wave(t, 0.9);
        if (_bubblePulsing) BubbleAiIcon.Opacity = 1 - 0.55 * Wave(t, 0.9);
        if (_eqRunning)
            for (int i = 0; i < EqPeriods.Length && i < Equalizer.Children.Count; i++)
                ((ScaleTransform)Equalizer.Children[i].RenderTransform).ScaleY = 0.25 + 0.75 * Wave(t, EqPeriods[i]);
    }

    /// <summary>0 → 1 → 0 yumuşak dalga; <paramref name="half"/> yarım turun saniyesi.</summary>
    static double Wave(double t, double half) => 0.5 - 0.5 * Math.Cos(Math.PI * t / half);

    void SetBeat(ref bool flag, bool on)
    {
        flag = on;
        _beat.IsEnabled = _spinning || _eqRunning || _discSpinning || _aiPulsing || _bubbleSpinning || _bubblePulsing;
    }

    void SetSpinner(bool on) => SetBeat(ref _spinning, on);

    void SetBubbleSpinner(bool on) => SetBeat(ref _bubbleSpinning, on);

    void SetEqualizer(bool on) => SetBeat(ref _eqRunning, on);

    void SetAiPulse(bool on)
    {
        SetBeat(ref _aiPulsing, on);
        if (!on) AiIcon.Opacity = 1;
    }

    void SetBubblePulse(bool on)
    {
        SetBeat(ref _bubblePulsing, on);
        if (!on) BubbleAiIcon.Opacity = 1;
    }

    void SetDiscSpin(bool on)
    {
        if (on == _discSpinning) return;
        // Kaldığı açıdan sürsün.
        if (on) _discOffset = _discSpin.Angle - DiscAngle % 360 + 360;
        SetBeat(ref _discSpinning, on);
    }

    // ---------- Boyut animasyonu, çentik geometrisi ve pencere bölgesi ----------

    void SetTarget(double w, double h)
    {
        if (w == _targetW && h == _targetH) return;

        _targetW = w;
        _targetH = h;
        if (!_animating)
        {
            _animating = true;
            _lastFrame = TimeSpan.Zero;
            CompositionTarget.Rendering += OnRendering;
        }
    }

    void OnRendering(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        double dt = _lastFrame == TimeSpan.Zero ? 1.0 / 60 : Math.Clamp((now - _lastFrame).TotalSeconds, 0, 0.1);
        if (now == _lastFrame) return;
        _lastFrame = now;

        // Kritik sönümlü yay benzeri yumuşatma, kare hızından bağımsız.
        double k = 1 - Math.Pow(1 - 0.22, dt * 60);
        _curW += (_targetW - _curW) * k;
        _curH += (_targetH - _curH) * k;

        bool done = Math.Abs(_targetW - _curW) < 0.5
                 && Math.Abs(_targetH - _curH) < 0.5;
        if (done)
        {
            _curW = _targetW;
            _curH = _targetH;
        }

        ApplySize();
        if (done)
        {
            CompositionTarget.Rendering -= OnRendering;
            _animating = false;
            if (_view.Kind != IslandViewKind.Video) FitWindow((BaseWidth, BaseHeight));
            UpdateVideoThumbnail();
        }
    }

    void ApplySize()
    {
        double center = _baseWidth / 2;
        _currentGeometry = NotchGeometry.Build(center, _curW, _curH, _maxRadius, MaxEar, outline: false);
        ShapeFill.Data = _currentGeometry;
        ApplyClearBacking();
        ShapeRim.Data = NotchGeometry.Build(center, _curW, _curH, _maxRadius, MaxEar, outline: true);
        // 2 px çizgiyi şekle kırpmak tam 1 px iç kenar ışığı verir (pencere bölgesi tarafından kesilmez).
        ShapeRim.Clip = _currentGeometry;

        var (left, width) = IslandLayout.CenteredSpan(center, _curW, VisualTreeHelper.GetDpi(this).DpiScaleX * _size);
        Canvas.SetLeft(Island, left);
        Island.Width = width;
        Island.Height = _curH;

        UpdateRegion();
        if (!_animating) UpdateVideoThumbnail();
    }

    internal void SetVideo(ChromeVideo? video)
    {
        _video = video;
        if (video == null)
        {
            Machine.SetVideo(null);
            _videoThumbnail?.Hide();
        }
        else
        {
            int width = video.Source.Right - video.Source.Left;
            int height = video.Source.Bottom - video.Source.Top;
            double aspect = width > 0 && height > 0 ? (double)width / height : 16.0 / 9;
            Machine.SetVideo(new VideoInfo(video.Title, aspect));
        }
        Refresh();
    }

    void UpdateVideoThumbnail()
    {
        if (_video == null || _shownPanel != VideoPanel || _animating || _away || _hwnd == IntPtr.Zero)
        {
            _videoThumbnail?.Hide();
            return;
        }
        try
        {
            UpdateLayout();
            if (VideoFrame.ActualWidth <= 0 || VideoFrame.ActualHeight <= 0)
            {
                _videoThumbnail?.Hide();
                return;
            }
            var transform = VideoFrame.TransformToAncestor(this);
            var topLeft = transform.Transform(new Point(0, 0));
            var bottomRight = transform.Transform(new Point(VideoFrame.ActualWidth, VideoFrame.ActualHeight));
            var dpi = VisualTreeHelper.GetDpi(this);
            var destination = new Win32.RECT
            {
                Left = (int)Math.Round(topLeft.X * dpi.DpiScaleX),
                Top = (int)Math.Round(topLeft.Y * dpi.DpiScaleY),
                Right = (int)Math.Round(bottomRight.X * dpi.DpiScaleX),
                Bottom = (int)Math.Round(bottomRight.Y * dpi.DpiScaleY),
            };
            if (destination.Right <= destination.Left || destination.Bottom <= destination.Top)
            {
                _videoThumbnail?.Hide();
                return;
            }
            _videoThumbnail ??= new Notch.VideoThumbnail(_hwnd);
            _videoThumbnail.Show(_video.Window, _video.Source, destination);
        }
        catch
        {
            _videoThumbnail?.Hide();
        }
    }

    void FitWindow((double Width, double Height) size)
    {
        if (size == (_baseWidth, _baseHeight)) return;
        (_baseWidth, _baseHeight) = size;
        (Width, Height) = (size.Width * _size, size.Height * _size);
        PositionWindow();
    }

    readonly DispatcherTimer _videoSave = new() { Interval = TimeSpan.FromMilliseconds(600) };

    void ResizeVideo(double delta)
    {
        double scale = IslandLayout.StepVideoScale(_settings.VideoScale, delta);
        if (scale == _settings.VideoScale || _view.Kind != IslandViewKind.Video) return;
        _settings.VideoScale = scale;
        // Animasyon sırasında video gizlenir; her adımda yanıp sönmesin diye yeni boya doğrudan geçilir.
        if (!_animating) (_curW, _curH) = (_targetW, _targetH) = IslandLayout.SizeFor(_view, false, _fullscreen, videoScale: scale);
        Refresh();
        ApplySize();
        _videoSave.Stop();
        _videoSave.Start();
    }

    void Video_MouseWheel(object sender, MouseWheelEventArgs e) { e.Handled = true; ResizeVideo(e.Delta); }
    void VideoLarger_Click(object sender, RoutedEventArgs e) => ResizeVideo(120);
    void VideoSmaller_Click(object sender, RoutedEventArgs e) => ResizeVideo(-120);

    void VideoDismiss_Click(object sender, RoutedEventArgs e)
    {
        _video = null;
        Machine.SetVideo(null);
        _videoThumbnail?.Hide();
        Refresh();
        VideoDismissed?.Invoke();
    }

    void UpdateRegion(bool force = false)
    {
        if (_hwnd == IntPtr.Zero || _currentGeometry == null) return;
        var target = PresentationSource.FromVisual(this)?.CompositionTarget;
        double scaleX = (target?.TransformToDevice.M11 ?? 1.0) * _size;
        double scaleY = (target?.TransformToDevice.M22 ?? 1.0) * _size;

        var key = (_curW, _curH, scaleX, scaleY);
        if (!force && _lastRegionKey == key) return;
        _lastRegionKey = key;

        Glass.SetGeometryRegion(_hwnd, _currentGeometry, scaleX, scaleY);
    }

    // ---------- Fare ----------

    void Island_MouseEnter(object sender, MouseEventArgs e)
    {
        _leaveCheck.Stop();
        _outsideSince = null;
        if (_hovered) return;
        _hovered = true;
        Refresh();
    }

    // Büyürken pencere bölgesi fareyi bir an dışarıda
    // bırakabilir; hemen küçülmek kenara yakın noktalarda büyü-küçül döngüsüne yol açıyordu. Ayrılmak için fare
    // adanın şimdiki ve hedef alanından (biraz payla) 120 ms boyunca dışarıda kalmalı.
    void Island_MouseLeave(object sender, MouseEventArgs e)
    {
        if (!_hovered) return;
        _outsideSince = null;
        _leaveCheck.Start();
    }

    void CheckLeave()
    {
        // Yazarken fare adadan çıkabilir; panel yazma bitene kadar açık kalır.
        if (!_hovered || _editing || Island.IsMouseOver) { _leaveCheck.Stop(); _outsideSince = null; return; }
        if (CursorInHoverZone()) { _outsideSince = null; return; }
        var now = DateTime.UtcNow;
        _outsideSince ??= now;
        if (now - _outsideSince.Value < TimeSpan.FromMilliseconds(120)) return;
        _leaveCheck.Stop();
        _outsideSince = null;
        _hovered = false;
        Refresh();
    }

    bool CursorInHoverZone()
    {
        if (_hwnd == IntPtr.Zero || !GetCursorPos(out var p)) return false;
        var cursor = RootCanvas.PointFromScreen(new Point(p.X, p.Y));
        double w = Math.Max(_curW, _targetW), h = Math.Max(_curH, _targetH);
        var zone = new Rect((_baseWidth - w) / 2, 0, w, h);
        zone.Inflate(6, 6);
        return zone.Contains(cursor);
    }

    [StructLayout(LayoutKind.Sequential)] struct CursorPoint { public int X, Y; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out CursorPoint p);

    void Island_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (IsInsideButton(e.OriginalSource as DependencyObject)) return;
        if (_view.Kind == IslandViewKind.Video && _video != null) { Win32.FocusWindow(_video.Window); e.Handled = true; return; }
        if (_view is { Kind: IslandViewKind.Update, Update: { } update })
        {
            Machine.DismissUpdate();
            Services.UpdateService.Open(update);
            Refresh();
            e.Handled = true;
            return;
        }
        if (_view.DownloadCard is { Done: true } download)
        {
            Machine.DismissDownload();
            Services.DownloadService.Reveal(download);
            Refresh();
            e.Handled = true;
            return;
        }
        if (_view is { Kind: IslandViewKind.Notice, Notice: { } notice })
        {
            Machine.DismissNotice();
            Services.NotificationService.Open(notice);
            Refresh();
            e.Handled = true;
            return;
        }
        if (_view.Kind == IslandViewKind.Reminder)
        {
            Machine.DismissReminder();
            Refresh();
            e.Handled = true;
            return;
        }
        if (_view.Kind == IslandViewKind.LimitAlert)
        {
            Machine.DismissLimitAlert(DateTime.UtcNow);
            Refresh();
            e.Handled = true;
            return;
        }
    }

    // ---------- Yazı yazma ----------

    // Ada normalde odağı hiç almaz (WS_EX_NOACTIVATE). Yalnızca yazı kutusuna tıklanınca alır, bitince önceki pencereye geri verir.
    bool _editing;
    IntPtr _focusBefore;

    void BeginEdit(Notch.EditBox box)
    {
        Dispatcher.BeginInvoke(box.FocusInput, DispatcherPriority.Input);
        if (_editing) return;
        _editing = true;
        _focusBefore = Win32.GetForegroundWindow();
        SetActivatable(true);
        Win32.FocusWindow(_hwnd);
    }

    void EndEdit(bool returnFocus)
    {
        if (!_editing) return;
        _editing = false;
        Keyboard.ClearFocus();
        SetActivatable(false);
        if (returnFocus && Win32.GetForegroundWindow() == _hwnd) Win32.FocusWindow(_focusBefore);
        _leaveCheck.Start();
    }

    void SetActivatable(bool on)
    {
        long style = Win32.GetWindowLongPtr(_hwnd, Win32.GWL_EXSTYLE).ToInt64();
        Win32.SetWindowLongPtr(_hwnd, Win32.GWL_EXSTYLE, new IntPtr(on ? style & ~Win32.WS_EX_NOACTIVATE : style | Win32.WS_EX_NOACTIVATE));
    }

    // ---------- Dosya bırakma ----------

    bool AcceptsDrop(DragEventArgs e) => _pages.Contains(IslandPage.Shelf) && !Notch.ShelfPage.Dragging && e.Data.GetDataPresent(DataFormats.FileDrop);

    void Island_DragEnter(object sender, DragEventArgs e)
    {
        Island_DragOver(sender, e);
        if (e.Effects == DragDropEffects.None) return;
        _leaveCheck.Stop();
        _outsideSince = null;
        if (!_hovered)
        {
            _hovered = true;
            Refresh();
        }
        if (_panelOpen) GoToPage(IslandPage.Shelf);
    }

    void Island_DragOver(object sender, DragEventArgs e)
    {
        // Raf yalnızca yolu tutar. Kaynak "taşı" sanıp dosyayı silmesin diye taşıma hiç kabul edilmez.
        e.Effects = !AcceptsDrop(e) ? DragDropEffects.None
            : e.AllowedEffects & DragDropEffects.Link | (e.AllowedEffects.HasFlag(DragDropEffects.Link) ? 0 : e.AllowedEffects & DragDropEffects.Copy);
        e.Handled = true;
    }

    // Sürüklerken fare olayları gelmez; ayrılmayı imleç konumuna bakan zamanlayıcı anlar.
    void Island_DragLeave(object sender, DragEventArgs e) => _leaveCheck.Start();

    void Island_Drop(object sender, DragEventArgs e)
    {
        Island_DragOver(sender, e);
        if (e.Effects != DragDropEffects.None && e.Data.GetData(DataFormats.FileDrop) is string[] paths) Shelf.Add(paths);
        _leaveCheck.Start();
    }

    static bool IsInsideButton(DependencyObject? source)
    {
        while (source != null)
        {
            if (source is ButtonBase or ScrollBar) return true;
            source = source is Visual or Visual3D
                ? VisualTreeHelper.GetParent(source)
                : LogicalTreeHelper.GetParent(source);
        }
        return false;
    }

    /// <summary>Bildirim metnini gerçek TextBlock genişliğinde ölçer; tek satıra sığıyorsa boy değişmez.</summary>
    double MeasureNoticeHeight(AppNotice notice)
    {
        if (_measuredNotice == notice && _measuredNoticeEnglish == Lang.English)
            return _measuredNoticeHeight;

        const double textWidth = IslandLayout.NoticeWidth - 16 - 12; // Body (8+8) ve NoticePanel (6+6) kenar payı
        string body = notice.Body.ReplaceLineEndings("\n").Trim();
        NoticeApp.Text = notice.App;
        NoticeBody.TextWrapping = TextWrapping.NoWrap;
        NoticeBody.TextTrimming = TextTrimming.None;
        NoticeBody.Text = notice.SingleLine;
        NoticeBody.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double singleW = NoticeBody.DesiredSize.Width;
        double singleH = NoticeBody.DesiredSize.Height;

        NoticeBody.TextWrapping = TextWrapping.Wrap;
        NoticeBody.Text = body;
        NoticeBody.Measure(new Size(textWidth, double.PositiveInfinity));
        double wrappedH = NoticeBody.DesiredSize.Height;

        bool fitsOneLine = !body.Contains('\n') && singleW <= textWidth + 0.5 && wrappedH <= singleH + 1.0;
        double height = IslandLayout.NoticeHeight;
        if (!fitsOneLine)
        {
            NoticeApp.Measure(new Size(textWidth, double.PositiveInfinity));
            NoticeHint.Text = NoticeHintText(notice);
            NoticeHint.Visibility = Visibility.Visible;
            NoticeHint.Measure(new Size(textWidth, double.PositiveInfinity));
            height = Math.Ceiling(NoticeApp.DesiredSize.Height + wrappedH + NoticeHint.DesiredSize.Height);
        }

        _measuredNotice = notice;
        _measuredNoticeEnglish = Lang.English;
        _measuredNoticeHeight = height;
        _appliedNotice = null;
        return height;
    }

    void ApplyNoticeView(AppNotice notice)
    {
        double measured = MeasureNoticeHeight(notice);
        bool expanded = _hovered && measured > IslandLayout.NoticeHeight;
        var key = (notice, expanded, Lang.English);
        if (_appliedNotice == key) return;
        bool sameNotice = _appliedNotice?.Notice == notice;
        _appliedNotice = key;

        NoticeApp.Text = notice.App;
        if (expanded)
        {
            NoticeBody.Text = notice.Body.ReplaceLineEndings("\n").Trim();
            NoticeBody.TextWrapping = TextWrapping.Wrap;
            NoticeBody.TextTrimming = TextTrimming.None;
            NoticeHint.Text = NoticeHintText(notice);
            NoticeHint.Visibility = Visibility.Visible;
            NoticeScroll.VerticalScrollBarVisibility = measured > IslandLayout.MaxNoticeHeight
                ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
            NoticePanel.Height = Math.Clamp(measured, IslandLayout.NoticeHeight, IslandLayout.MaxNoticeHeight);
        }
        else
        {
            NoticeBody.Text = notice.SingleLine;
            NoticeBody.TextWrapping = TextWrapping.NoWrap;
            NoticeBody.TextTrimming = TextTrimming.CharacterEllipsis;
            NoticeHint.Visibility = Visibility.Collapsed;
            NoticeScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            NoticePanel.Height = IslandLayout.NoticeHeight;
        }
        if (!sameNotice || !expanded) NoticeScroll.ScrollToTop();
    }

    static string NoticeHintText(AppNotice notice) => notice.OpensTaskManager
        ? Lang.T("Görev Yöneticisi'ni açmak için tıkla") : Lang.T("Uygulamayı açmak için tıkla");

}
