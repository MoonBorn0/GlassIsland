using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using GlassIsland.App.Dock;
using GlassIsland.App.Native;
using GlassIsland.Core;

namespace GlassIsland.App;

/// <summary>
/// Ekranın altında ortada yüzen koyu/açık cam dock penceresi.
/// Görünürlük settings.Dock ve tam ekran bastırmasına bağlıdır; dış alan tıklamayı geçirir.
/// </summary>
public partial class DockWindow : Window
{
    DockStyle _style;
    DockMetrics Metrics => DockGeometry.Metrics(_style);
    // Çentikte çalışanlarla yalnızca sabitlenmiş olanların arasındaki çizgi.
    readonly Border _groupDivider = new() { Width = 1, Height = 26, Margin = new Thickness(0, 0, TileGap, 0) };
    int _dividerIndex = -1;
    const double TileWidth = 44.0;
    const double TileHeight = 50.0;
    const double TileGap = 4.0;
    const double IconSize = 36.0;

    static readonly CultureInfo TrCulture = CultureInfo.GetCultureInfo("tr-TR");
    static readonly Duration HoverAnimDuration = new(TimeSpan.FromMilliseconds(140));
    // Üstüne gelinen simge büyüyüp yukarı kalkar; dock şeridinin (56 px) içinde kalacak kadar.
    const double HoverScale = 1.4, HoverLift = -12.0;
    // Büyüyen simgenin dock'un üstüne taşabileceği boşluk (DIP).
    const double HoverOverflow = 26.0;
    Rect? _hoverBand;
    DispatcherTimer? _hoverBandOff;

    // Otomatik gizleme: 0 = ekranın altına kaymış (tıklanmaz), 1 = görünür.
    // Gizliyken alt kenarda ortada duran ince cam tutamak; açılırken dock'a dönüşür.
    const double HandleHeight = 6.0;
    double _sheenBase = 1.0;
    static readonly TimeSpan HideDelay = TimeSpan.FromMilliseconds(650);
    double _reveal, _revealTarget;
    DateTime _lastInside;
    DispatcherTimer? _edgeTimer;
    Rect _dockBounds; // tam görünür dock'un kanvas koordinatları
    static readonly Duration PressAnimDuration = new(TimeSpan.FromMilliseconds(70));
    static readonly CubicEase EaseOut = FrozenEase();

    // Başlatıcı ile aynı koyu / açık cam paleti
    static readonly SolidColorBrush DarkAcrylicFill = Frozen(Color.FromArgb(0xD8, 0x0E, 0x0F, 0x14));
    static readonly SolidColorBrush DarkOpaqueFill = Frozen(Color.FromArgb(0xFF, 0x0E, 0x0F, 0x14));
    static readonly SolidColorBrush LightAcrylicFill = Frozen(Color.FromArgb(0xD0, 0xF4, 0xF6, 0xFA));
    static readonly SolidColorBrush LightOpaqueFill = Frozen(Color.FromArgb(0xF2, 0xF4, 0xF6, 0xFA));

    static readonly SolidColorBrush DarkContextAcrylicFill = Frozen(Color.FromArgb(0xEC, 0x0E, 0x0F, 0x14));
    static readonly SolidColorBrush DarkContextOpaqueFill = Frozen(Color.FromArgb(0xFA, 0x0E, 0x0F, 0x14));
    static readonly SolidColorBrush LightContextAcrylicFill = Frozen(Color.FromArgb(0xEC, 0xF4, 0xF6, 0xFA));
    static readonly SolidColorBrush LightContextOpaqueFill = Frozen(Color.FromArgb(0xFA, 0xF4, 0xF6, 0xFA));

    static readonly SolidColorBrush DarkForeground = Frozen(Color.FromRgb(0xF5, 0xF7, 0xFF));
    static readonly SolidColorBrush LightForeground = Frozen(Color.FromRgb(0x14, 0x16, 0x1C));
    static readonly SolidColorBrush DarkMutedForeground = Frozen(Color.FromArgb(0x9E, 0xF5, 0xF7, 0xFF));
    static readonly SolidColorBrush LightMutedForeground = Frozen(Color.FromArgb(0x8C, 0x14, 0x16, 0x1C));

    static readonly SolidColorBrush DarkHoverBrush = Frozen(Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush LightHoverBrush = Frozen(Color.FromArgb(0x18, 0x14, 0x16, 0x1C));
    static readonly SolidColorBrush DarkPressedBrush = Frozen(Color.FromArgb(0x32, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush LightPressedBrush = Frozen(Color.FromArgb(0x2A, 0x14, 0x16, 0x1C));

    static readonly SolidColorBrush DividerDarkBrush = Frozen(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush DividerLightBrush = Frozen(Color.FromArgb(0x22, 0x14, 0x16, 0x1C));

    static readonly SolidColorBrush ActivePillDarkBrush = Frozen(Color.FromRgb(0x8F, 0xB8, 0xFF));
    static readonly SolidColorBrush ActivePillLightBrush = Frozen(Color.FromRgb(0x2B, 0x64, 0xC8));
    static readonly SolidColorBrush RunningDotDarkBrush = Frozen(Color.FromArgb(0xB8, 0xF5, 0xF7, 0xFF));
    static readonly SolidColorBrush RunningDotLightBrush = Frozen(Color.FromArgb(0x99, 0x14, 0x16, 0x1C));

    static readonly SolidColorBrush DarkTooltipBg = Frozen(Color.FromArgb(0xF0, 0x0E, 0x0F, 0x14));
    static readonly SolidColorBrush LightTooltipBg = Frozen(Color.FromArgb(0xF5, 0xF4, 0xF6, 0xFA));
    static readonly SolidColorBrush DarkTooltipBorder = Frozen(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush LightTooltipBorder = Frozen(Color.FromArgb(0x24, 0x14, 0x16, 0x1C));

    static readonly SolidColorBrush ChargingDarkBrush = Frozen(Color.FromRgb(0x6E, 0xE7, 0x9C));
    static readonly SolidColorBrush ChargingLightBrush = Frozen(Color.FromRgb(0x1A, 0x8C, 0x49));
    static readonly SolidColorBrush DarkAccentBrush = Frozen(Color.FromRgb(0xFF, 0x5C, 0x7A));
    static readonly SolidColorBrush LightAccentBrush = Frozen(Color.FromRgb(0xD6, 0x3B, 0x5B));
    static readonly SolidColorBrush DangerDarkBrush = Frozen(Color.FromRgb(0xFF, 0x7A, 0x7A));
    static readonly SolidColorBrush DangerLightBrush = Frozen(Color.FromRgb(0xD1, 0x34, 0x38));

    static readonly PathGeometry EmptyGeometry = FrozenEmptyGeometry();

    sealed class DockTileVisual
    {
        public string Id { get; }
        public DockItem Item { get; set; }
        public Button TileButton { get; }
        public Border? Chip { get; set; }
        public TextBlock NameText { get; } = new() { FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        public TextBlock TitleText { get; } = new() { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
        public Image IconImage { get; }
        public TextBlock FallbackText { get; }
        public ScaleTransform IconScale { get; }
        public TranslateTransform IconLift { get; }
        public StackPanel IndicatorPanel { get; }
        public Border IndicatorPrimary { get; }
        public Border IndicatorSecondary { get; }
        public ImageSource? LastIcon { get; set; }
        public bool MiddlePressed { get; set; }
        public Border Badge { get; } = new()
        {
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1.3),
            BorderBrush = DarkOpaqueFill, IsHitTestVisible = false, Visibility = Visibility.Collapsed
        };

        public DockTileVisual(
            DockItem item,
            Button tileButton,
            Image iconImage,
            TextBlock fallbackText,
            ScaleTransform iconScale,
            TranslateTransform iconLift,
            StackPanel indicatorPanel,
            Border indicatorPrimary,
            Border indicatorSecondary)
        {
            Id = item.Id;
            Item = item;
            TileButton = tileButton;
            IconImage = iconImage;
            FallbackText = fallbackText;
            IconScale = iconScale;
            IconLift = iconLift;
            IndicatorPanel = indicatorPanel;
            IndicatorPrimary = indicatorPrimary;
            IndicatorSecondary = indicatorSecondary;
        }
    }

    readonly IDockBackend _backend;
    AppSettings _settings;
    IntPtr _hwnd;

    readonly Brush? _darkRimBrush;
    readonly Brush? _lightRimBrush;
    readonly Style? _appTileStyle;
    readonly FontFamily? _iconFont;

    readonly Dictionary<string, DockTileVisual> _tilesById = new(StringComparer.OrdinalIgnoreCase);
    readonly List<DockTileVisual> _orderedTiles = new();
    readonly DispatcherTimer _tickTimer;

    bool _initialPlaced;
    bool _suppressed;
    bool _effectivelyVisible;
    bool _animating;
    double _curWidth = DockGeometry.MinDockWidth;
    double _targetWidth = DockGeometry.MinDockWidth;
    TimeSpan _lastFrame;

    DockItem? _contextMenuItem;
    string? _lastMinuteKey;
    string? _lastStatusSignature;

    PathGeometry? _currentGeometry;
    (bool Visible, double CanvasW, double CanvasH, double DockW, double ScaleX, double ScaleY)? _lastRegionKey;

    bool IsEffectivelyVisible => _settings.Dock && !_suppressed;
    internal DockDisplays? SecondaryDisplays { get; set; }
    internal event Action<FrameworkElement>? OdaRequested;
    OdaState _odaState = new(false, 0);
    /// <summary>Başlat panelinin hizalanacağı yer: düğmesi, o çıkarılmışsa dock'un kendisi.</summary>
    internal FrameworkElement StartAnchor => _settings.Shows(BarItems.Start) ? StartButton : DockContainer;

    public DockWindow(AppSettings settings, IDockBackend backend)
    {
        _settings = settings;
        _style = DockLook.StyleFor(settings.FloatingDock, anyRunning: false);
        _backend = backend;
        InitializeComponent();

        _darkRimBrush = ShapeRim.Stroke;
        _lightRimBrush = TryFindResource("GlassRimBrushLight") as Brush ?? _darkRimBrush;
        _appTileStyle = TryFindResource("DockAppTileButton") as Style;
        _iconFont = TryFindResource("IconFont") as FontFamily;

        StartIconPath.Data = SourceIcons.DockStartGeometry;
        ItemContextPopup.CustomPopupPlacementCallback = PlaceContextMenuPopup;
        LightDismiss.Attach(ItemContextPopup);
        _previewTimer.Tick += PreviewTick;
        IsVisibleChanged += (_, _) => { if (!IsVisible) CancelInteractions(); };

        RootCanvas.Visibility = settings.Dock ? Visibility.Visible : Visibility.Collapsed;

        SourceInitialized += OnSourceInitialized;
        SizeChanged += OnWindowSizeChanged;
        _backend.Changed += OnBackendChanged;

        _tickTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => OnTick(), Dispatcher);
        _edgeTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(40), DispatcherPriority.Input, (_, _) => CheckEdge(), Dispatcher);

        ApplyTheme();
    }

    protected override void OnClosed(EventArgs e)
    {
        CancelInteractions();
        _backend.Changed -= OnBackendChanged;
        SizeChanged -= OnWindowSizeChanged;
        _tickTimer.Stop();
        _edgeTimer?.Stop();
        _hoverBandOff?.Stop();
        StopAnimation();
        CloseContextMenu();
        base.OnClosed(e);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        // Pencere konumunu AppBar (backend) yönetir; yalnızca geometri/bölgeyi yeni DPI ölçeğiyle yenile.
        if (_hwnd != IntPtr.Zero)
            ApplyLayout(forceRegion: true);
    }

    void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        if (HwndSource.FromHwnd(_hwnd) is { } src)
            src.CompositionTarget.BackgroundColor = Colors.Transparent;
        Glass.PrepareWindow(_hwnd);

        // Yalnızca ilk yerleşim: bir kez gösterildikten sonra pencere konumu backend'in ABM_SETPOS'una bırakılır.
        if (!_initialPlaced)
        {
            _initialPlaced = true;
            Left = 0;
            Width = SystemParameters.PrimaryScreenWidth;
            Height = DockGeometry.WindowHeight;
            Top = SystemParameters.PrimaryScreenHeight - Height;
        }

        ApplyTheme();
        SyncVisibility(forceRegion: true);
    }

    void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_hwnd == IntPtr.Zero) return;
        if (!IsEffectivelyVisible)
        {
            UpdateRegion(force: true);
            return;
        }

        double maxW = DockGeometry.MaxDockWidthFor(GetCanvasWidth());
        _targetWidth = Math.Clamp(ComputeTargetWidth(), Math.Min(DockGeometry.MinDockWidth, maxW), maxW);
        if (!_animating) _curWidth = _targetWidth;
        ApplyLayout(forceRegion: true);
    }

    // ---------- Dış API (sabit imzalar) ----------

    public void ApplySettings(AppSettings settings)
    {
        _settings = settings;
        _lastStatusSignature = null;
        ApplyTheme();
        SyncVisibility(forceRegion: true);
    }

    /// <summary>Tam ekran uygulama ön plandayken true: dock tamamen gizlenir.</summary>
    public void SetSuppressed(bool suppressed)
    {
        if (suppressed == _suppressed) return;
        _suppressed = suppressed;
        SyncVisibility(forceRegion: true);
    }

    // ---------- Görünürlük ve tema ----------

    void SyncVisibility(bool forceRegion)
    {
        bool shouldShow = IsEffectivelyVisible;
        if (!shouldShow) CancelInteractions();
        if (_hwnd == IntPtr.Zero)
        {
            if (!shouldShow)
            {
                CloseContextMenu();
                _tickTimer.Stop();
                _edgeTimer?.Stop();
                StopAnimation();
            }
            RootCanvas.Visibility = shouldShow ? Visibility.Visible : Visibility.Collapsed;
            return;
        }

        bool visibilityChanged = shouldShow != _effectivelyVisible;
        _effectivelyVisible = shouldShow;

        if (!shouldShow)
        {
            CloseContextMenu();
            _tickTimer.Stop();
            _edgeTimer?.Stop();
            StopAnimation();
            if (!_settings.Dock)
            {
                // Kapalı dock simgeleri bellekte tutmasın.
                _tilesById.Clear();
                _orderedTiles.Clear();
                AppsPanel.Children.Clear();
                _dividerIndex = -1;
            }
            RootCanvas.Visibility = Visibility.Collapsed;
            UpdateRegion(force: true);
            return;
        }

        RootCanvas.Visibility = Visibility.Visible;
        RefreshClock(force: visibilityChanged);
        RefreshStatus(force: true, animateWidthOnChange: false);
        RefreshItems(animateWidth: !visibilityChanged);

        if (!visibilityChanged && forceRegion)
            ApplyLayout(forceRegion: true);

        if (!_tickTimer.IsEnabled)
            _tickTimer.Start();
        if (_edgeTimer is { IsEnabled: false })
            _edgeTimer.Start();
    }

    // ---------- Otomatik gizleme ----------

    /// <summary>
    /// Fare bu ekranın alt kenarına değince dock yukarı kayar; dock'tan (ya da açık menüsünden) çıkınca kısa bir
    /// gecikmeyle aşağı iner. Gizliyken pencere bölgesi boştur: tıklamalar alttaki uygulamaya gider.
    /// </summary>
    void CheckEdge()
    {
        if (_hwnd == IntPtr.Zero || !IsEffectivelyVisible) return;
        if (!GetCursorPos(out var p) || !Win32.GetWindowRect(_hwnd, out var r)) return;
        var target = PresentationSource.FromVisual(this)?.CompositionTarget;
        double sx = target?.TransformToDevice.M11 ?? 1.0, sy = target?.TransformToDevice.M22 ?? 1.0;

        double handleHalf = (Metrics.HandleWidth / 2 + 10) * sx, center = (r.Left + r.Right) / 2.0;
        bool atEdge = (p.X >= r.Left && p.X < r.Right && p.Y >= r.Bottom - 2)
            || (Math.Abs(p.X - center) <= handleHalf && p.Y >= r.Bottom - (HandleHeight + 6) * sy && p.Y < r.Bottom);
        // Gizliyken ve fare alt kenarda değilken başka bir şeye bakmaya gerek yok (saniyede 25 kez çalışır).
        if (_revealTarget == 0 && !atEdge) return;
        var dock = new Rect(r.Left + _dockBounds.X * sx, r.Top + (_dockBounds.Y - HoverOverflow) * sy,
            _dockBounds.Width * sx, (_dockBounds.Height + HoverOverflow + Metrics.Bottom) * sy);
        dock.Inflate(6 * sx, 6 * sy);
        bool overDock = _revealTarget > 0 && dock.Contains(p.X, p.Y);
        // Dock'tan açılan Başlat/tepsi/saat panelleri kendi pencerelerimiz: açıkken dock da açık kalsın.
        bool ownForeground = Win32.GetWindowThreadProcessId(Win32.GetForegroundWindow(), out uint fgPid) != 0
            && fgPid == Environment.ProcessId;
        // Fare yakalaması yalnızca bir tuş gerçekten basılıyken sayılır: takılı kalan bir yakalama dock'u açık tutmasın.
        bool dragging = Mouse.Captured != null && (Mouse.LeftButton == MouseButtonState.Pressed || Mouse.RightButton == MouseButtonState.Pressed);
        bool busy = ItemContextPopup.IsOpen || dragging || ownForeground || LightDismiss.AnyOpen;

        var now = DateTime.UtcNow;
        if (atEdge || overDock || (busy && _revealTarget > 0))
        {
            _lastInside = now;
            SetReveal(true);
        }
        else if (_revealTarget > 0 && now - _lastInside > HideDelay)
            SetReveal(false);
    }

    void SetReveal(bool show)
    {
        double t = show ? 1 : 0;
        if (_revealTarget == t) return;
        _revealTarget = t;
        if (show && _style == DockStyle.Notch) RefreshStatus(false, true);
        // Açılırken her şeyin üstüne al: tıklama asla arkadaki pencereye geçmesin.
        if (show) Win32.SetWindowPos(_hwnd, -1 /* HWND_TOPMOST */, 0, 0, 0, 0, 0x13 /* NOSIZE | NOMOVE | NOACTIVATE */);
        StartAnimation();
    }

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);

    void ApplyTheme()
    {
        bool light = _settings.LightGlass;
        var primaryFg = light ? LightForeground : DarkForeground;
        var mutedFg = light ? LightMutedForeground : DarkMutedForeground;
        var dividerBrush = light ? DividerLightBrush : DividerDarkBrush;
        var tintRim = GlassPaint.Rim(_settings);
        var rimBrush = tintRim ?? (light ? _lightRimBrush : _darkRimBrush);

        bool islands = _style == DockStyle.Islands;
        bool flat = islands || _style == DockStyle.Notch;
        double padding = Metrics.Padding;
        DockContent.Margin = new Thickness(padding, 0, padding, 0);
        LeftDivider.Visibility = RightDivider.Visibility = islands ? Visibility.Collapsed : Visibility.Visible;
        double separation = islands ? 2 * padding + DockGeometry.IslandGap : 0;
        LeftGroupPanel.Margin = new Thickness(0, 0, separation, 0);
        RightGroupPanel.Margin = new Thickness(separation, 0, 0, 0);
        _groupDivider.Background = dividerBrush;
        StartButton.Visibility = PartVisibility(BarItems.Start);
        SearchButton.Visibility = PartVisibility(BarItems.Search);
        OdaButton.Visibility = PartVisibility(BarItems.Oda);
        OdaButton.ToolTip = Lang.T("Oda sohbeti");
        TrayButton.Visibility = PartVisibility(BarItems.Tray);
        UpdateOdaDot();
        StatusButton.Visibility = PartVisibility(BarItems.Status);
        CollapseEmptyGroups();

        Foreground = primaryFg;
        var tintFill = GlassPaint.Fill(_settings, GlassPaint.SurfaceAlpha(_settings));
        if (tintFill != null)
        {
            ShapeFill.Fill = tintFill;
        }
        else
        {
            ShapeFill.Fill = _settings.Acrylic
                ? (light ? LightAcrylicFill : DarkAcrylicFill)
                : (light ? LightOpaqueFill : DarkOpaqueFill);
            if (flat && !light)
                ShapeFill.Fill = Frozen(Color.FromArgb(_settings.Acrylic ? (byte)0xEB : (byte)0xFF, 0x0A, 0x0B, 0x0F));
        }
        bool clear = GlassPaint.IsClear(_settings);
        var shadow = GlassPaint.TextShadow(_settings);
        _sheenBase = flat || clear ? 0 : light ? 0.45 : 1.0;
        ShapeSheen.Opacity = _sheenBase;
        ShapeRim.Stroke = rimBrush;
        RootCanvas.Effect = DockContent.Effect = shadow;

        var popupFill = GlassPaint.Fill(_settings, GlassPaint.PopupAlpha(_settings));

        Resources["DockHoverBrush"] = light ? LightHoverBrush : DarkHoverBrush;
        Resources["DockPressedBrush"] = light ? LightPressedBrush : DarkPressedBrush;
        Resources["DockTooltipBg"] = popupFill ?? (light ? LightTooltipBg : DarkTooltipBg);
        Resources["DockTooltipBorder"] = tintRim ?? (Brush)(light ? LightTooltipBorder : DarkTooltipBorder);
        Resources["DockTooltipFg"] = primaryFg;
        if (shadow != null) Resources["DockTextShadow"] = shadow;
        else Resources.Remove("DockTextShadow");

        if (_trayPopup is { IsOpen: true })
        {
            ThemeTrayPopup(_trayPopup);
        }

        StartIconPath.Fill = SourceIcons.DockStartBrush;
        LeftDivider.Background = dividerBrush;
        RightDivider.Background = dividerBrush;
        DateText.Foreground = mutedFg;

        // Sağ tık cam menüsü teması
        ContextMenuBorder.Background = popupFill ?? (_settings.Acrylic
            ? (light ? LightContextAcrylicFill : DarkContextAcrylicFill)
            : (light ? LightContextOpaqueFill : DarkContextOpaqueFill));
        ContextMenuBorder.BorderBrush = rimBrush;
        ContextMenuSheen.Opacity = clear ? 0 : light ? 0.45 : 1.0;
        ContextMenuContent.Effect = shadow;
        TextElement.SetForeground(ContextMenuBorder, primaryFg);
        ContextMenuTitle.Foreground = mutedFg;
        ContextMenuTitleDivider.Background = dividerBrush;
        ContextMenuCloseDivider.Background = dividerBrush;
        ContextOpenButton.Foreground = primaryFg;
        ContextNewWindowButton.Foreground = primaryFg;
        ContextPinButton.Foreground = primaryFg;
        ContextCloseButton.Foreground = light ? DangerLightBrush : DangerDarkBrush;

        // Mevcut uygulama karolarının tema fırçalarını güncelle
        for (int i = 0; i < _orderedTiles.Count; i++)
            ApplyTileVisualState(_orderedTiles[i]);
    }

    Visibility PartVisibility(string part) => _settings.Shows(part) ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Bütün düğmeleri çıkarılan grup, ayırıcısı ve boşluğuyla birlikte kalkar.</summary>
    void CollapseEmptyGroups()
    {
        LeftGroupPanel.Visibility = _settings.Shows(BarItems.Start) || _settings.Shows(BarItems.Search) ? Visibility.Visible : Visibility.Collapsed;
        RightGroupPanel.Visibility = _settings.Shows(BarItems.Oda) || _settings.Shows(BarItems.Tray) || _settings.Shows(BarItems.Status) || ClockButton.Visibility == Visibility.Visible
            ? Visibility.Visible : Visibility.Collapsed;
    }

    internal void SetOdaState(OdaState state)
    {
        _odaState = state;
        UpdateOdaDot();
    }

    void UpdateOdaDot()
    {
        if (OdaDot is null) return;
        if (_odaState.Voice)
        {
            OdaDot.Fill = _settings.LightGlass ? ChargingLightBrush : ChargingDarkBrush;
            OdaDot.Visibility = Visibility.Visible;
        }
        else if (_odaState.Unread > 0)
        {
            OdaDot.Fill = _settings.LightGlass ? LightAccentBrush : DarkAccentBrush;
            OdaDot.Visibility = Visibility.Visible;
        }
        else OdaDot.Visibility = Visibility.Collapsed;
    }

    void OdaButton_Click(object sender, RoutedEventArgs e)
    {
        CloseContextMenu();
        OdaRequested?.Invoke(OdaButton);
    }

    // ---------- Veri yenileme (backend.Changed + 1 sn saat/durum zamanlayıcısı) ----------

    void OnBackendChanged()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(OnBackendChanged);
            return;
        }
        if (!IsEffectivelyVisible) return;
        RefreshItems(animateWidth: true);
    }

    void OnTick()
    {
        if (!IsEffectivelyVisible)
        {
            _tickTimer.Stop();
            return;
        }

        RefreshClock(force: false);
        RefreshStatus(force: false, animateWidthOnChange: true);
        if (_style == DockStyle.Notch)
            foreach (var tile in _orderedTiles)
                if (tile.Item.Active && tile.Item.Running && RefreshChip(tile))
                    SetTargetWidth(ComputeTargetWidth());
    }

    void RefreshClock(bool force)
    {
        var localNow = DateTime.Now;
        string minuteKey = $"{localNow.Year}-{localNow.DayOfYear}-{localNow.Hour}:{localNow.Minute}";
        if (!force && minuteKey == _lastMinuteKey) return;
        _lastMinuteKey = minuteKey;

        ClockText.Text = localNow.ToString("HH:mm", TrCulture);
        DateText.Text = FormatShortDate(localNow);
    }

    static string FormatShortDate(DateTime localNow)
    {
        string month = localNow.ToString("MMM", TrCulture).TrimEnd('.');
        if (month.Length > 0)
            month = char.ToUpper(month[0], TrCulture) + month.Substring(1);
        return $"{localNow.Day} {month}";
    }

    void RefreshStatus(bool force, bool animateWidthOnChange)
    {
        var status = _settings.Shows(BarItems.Status) ? SafeGetStatus() : NoStatus;
        bool light = _settings.LightGlass;
        int vol = Math.Clamp(status.VolumePercent, 0, 100);
        int? bat = status.BatteryPercent is int b ? Math.Clamp(b, 0, 100) : null;

        string sig = $"{(light ? 'L' : 'D')}|{vol}|{(status.Muted ? 1 : 0)}|{(status.NetworkUp ? 1 : 0)}|{(status.Wifi ? 1 : 0)}|{bat?.ToString(CultureInfo.InvariantCulture) ?? "-"}|{(status.Charging ? 1 : 0)}";
        if (!force && sig == _lastStatusSignature) return;
        _lastStatusSignature = sig;

        var primaryFg = light ? LightForeground : DarkForeground;
        var mutedFg = light ? LightMutedForeground : DarkMutedForeground;
        var chargingFg = light ? ChargingLightBrush : ChargingDarkBrush;
        var dangerFg = light ? DangerLightBrush : DangerDarkBrush;

        if (!status.NetworkUp)
        {
            NetworkGlyph.Text = "\uF384";
            NetworkGlyph.Foreground = mutedFg;
        }
        else if (status.Wifi)
        {
            NetworkGlyph.Text = "\uE701";
            NetworkGlyph.Foreground = primaryFg;
        }
        else
        {
            NetworkGlyph.Text = "\uE839";
            NetworkGlyph.Foreground = primaryFg;
        }

        VolumeGlyph.Text = status.Muted ? "\uE74F" : "\uE767";
        VolumeGlyph.Foreground = status.Muted ? mutedFg : primaryFg;

        var clock = PartVisibility(BarItems.Clock);
        bool clockChanged = ClockButton.Visibility != clock;
        ClockButton.Visibility = clock;
        CollapseEmptyGroups();
        bool hadBattery = BatteryPanel.Visibility == Visibility.Visible;
        if (bat is int pct)
        {
            BatteryPanel.Visibility = Visibility.Visible;
            var level = status.Charging ? Color.FromRgb(0x34, 0xC7, 0x59)
                : pct <= 20 ? Color.FromRgb(0xFF, 0x45, 0x3A)
                : light ? Color.FromRgb(0x1C, 0x1C, 0x1E) : Color.FromRgb(0xF2, 0xF2, 0xF4);
            var shell = light ? Color.FromArgb(0x73, 0x1C, 0x1C, 0x1E) : Color.FromArgb(0x80, 0xF2, 0xF2, 0xF4);
            BatteryBody.BorderBrush = new SolidColorBrush(shell);
            BatteryBody.Background = new SolidColorBrush(Color.FromArgb(0x1A, shell.R, shell.G, shell.B));
            BatteryNub.Background = new SolidColorBrush(shell);
            BatteryFill.Background = new LinearGradientBrush(Lighten(level, 0.22), level, 90);
            BatteryFill.Width = (27 - 2 * 1.2 - 2 * 1.8) * Math.Max(pct, 6) / 100.0;
            BatteryBolt.Visibility = status.Charging ? Visibility.Visible : Visibility.Collapsed;
            BatteryPercentText.Text = $"%{pct}";
            BatteryPercentText.Foreground = status.Charging ? chargingFg : pct <= 20 ? dangerFg : primaryFg;
        }
        else
        {
            BatteryPanel.Visibility = Visibility.Collapsed;
        }

        string netLabel = !status.NetworkUp ? "Ağ yok" : status.Wifi ? "Wi-Fi" : "Ethernet";
        string volLabel = status.Muted ? "Ses kapalı" : $"Ses %{vol}";
        string tip = bat is int bp
            ? $"{netLabel} · {volLabel} · Pil %{bp}{(status.Charging ? " (fişte)" : "")}"
            : $"{netLabel} · {volLabel}";
        StatusButton.ToolTip = tip;

        bool hasBattery = BatteryPanel.Visibility == Visibility.Visible;
        if (animateWidthOnChange && (clockChanged || hadBattery != hasBattery || _style == DockStyle.Islands))
            SetTargetWidth(ComputeTargetWidth());
    }

    static Color Lighten(Color c, double t) => Color.FromRgb(
        (byte)(c.R + (255 - c.R) * t), (byte)(c.G + (255 - c.G) * t), (byte)(c.B + (255 - c.B) * t));

    /// <summary>Uygulama açılıp kapandıkça çentik ile üç ada arasında geçer.</summary>
    void SetStyle(DockStyle style)
    {
        if (style == _style) return;
        CancelInteractions();
        CloseContextMenu();
        _hoverBandOff?.Stop();
        _hoverBand = null;
        AppsScrollViewer.ScrollToLeftEnd();
        _style = style;
        ApplyTheme();
        RefreshStatus(force: false, animateWidthOnChange: false);
    }

    void RefreshItems(bool animateWidth)
    {
        if (_dragging) return;
        var items = SafeGetItems();
        SetStyle(DockLook.StyleFor(_settings.FloatingDock, items.Any(i => i.Running)));
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var nextOrder = new List<DockTileVisual>(items.Count);

        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (string.IsNullOrEmpty(item.Id) || !seen.Add(item.Id)) continue;

            if (_tilesById.TryGetValue(item.Id, out var existing))
            {
                existing.Item = item;
                UpdateTileIcon(existing);
                ApplyTileVisualState(existing);
                nextOrder.Add(existing);
            }
            else
            {
                var created = CreateTileVisual(item);
                _tilesById[item.Id] = created;
                nextOrder.Add(created);
            }
        }

        if (_tilesById.Count != seen.Count)
        {
            var stale = new List<string>();
            foreach (var key in _tilesById.Keys)
                if (!seen.Contains(key)) stale.Add(key);
            for (int i = 0; i < stale.Count; i++)
                _tilesById.Remove(stale[i]);
        }

        int divider = -1;
        if (_style == DockStyle.Notch)
            (nextOrder, divider) = DockLook.RunningFirst(nextOrder, tile => tile.Item.Running);
        bool orderChanged = divider != _dividerIndex || nextOrder.Count != _orderedTiles.Count;
        _dividerIndex = divider;
        if (!orderChanged)
        {
            for (int i = 0; i < nextOrder.Count; i++)
            {
                if (!ReferenceEquals(nextOrder[i], _orderedTiles[i]))
                {
                    orderChanged = true;
                    break;
                }
            }
        }

        for (int i = 0; i < nextOrder.Count; i++)
            nextOrder[i].TileButton.Margin = new Thickness(0, 0, i == nextOrder.Count - 1 ? 0 : TileGap, 0);

        if (orderChanged)
        {
            ClosePreview();
            _orderedTiles.Clear();
            _orderedTiles.AddRange(nextOrder);
            AppsPanel.Children.Clear();
            for (int i = 0; i < _orderedTiles.Count; i++)
            {
                if (i == divider) AppsPanel.Children.Add(_groupDivider);
                AppsPanel.Children.Add(_orderedTiles[i].TileButton);
            }
        }

        if (_previewTile != null && (!_previewTile.Item.Running ||
            (_preview is { IsOpen: true } && !_preview.Matches(_backend.Windows(_previewTile.Item, _monitor)))))
            ClosePreview();

        // Açık bağlam menüsü varsa hedef öğe hâlâ listede mi kontrol et
        if (_contextMenuItem != null && ItemContextPopup.IsOpen)
        {
            if (_tilesById.TryGetValue(_contextMenuItem.Id, out var activeVis))
            {
                _contextMenuItem = activeVis.Item;
                var closeVis = _contextMenuItem.Running ? Visibility.Visible : Visibility.Collapsed;
                ContextMenuCloseDivider.Visibility = closeVis;
                ContextCloseButton.Visibility = closeVis;
            }
            else
            {
                CloseContextMenu();
            }
        }

        double targetW = ComputeTargetWidth();
        if (animateWidth) SetTargetWidth(targetW);
        else SnapWidth(targetW);
    }

    DockTileVisual CreateTileVisual(DockItem item)
    {
        var scale = new ScaleTransform(1.0, 1.0);
        var lift = new TranslateTransform(0.0, 0.0);
        var transformGroup = new TransformGroup();
        transformGroup.Children.Add(scale);
        transformGroup.Children.Add(lift);

        var iconImage = new Image
        {
            Width = IconSize,
            Height = IconSize,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
        };
        RenderOptions.SetBitmapScalingMode(iconImage, BitmapScalingMode.HighQuality);

        var fallbackText = new TextBlock
        {
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var iconHost = new Grid
        {
            Width = IconSize,
            Height = IconSize,
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 5, 0, 0),
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = transformGroup,
        };
        iconHost.Children.Add(iconImage);
        iconHost.Children.Add(fallbackText);

        var indicatorPrimary = new Border
        {
            Width = 4,
            Height = 4,
            CornerRadius = new CornerRadius(2),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var indicatorSecondary = new Border
        {
            Width = 4,
            Height = 4,
            CornerRadius = new CornerRadius(2),
            Margin = new Thickness(3, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
        };
        var indicatorPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Height = 4,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
        };
        indicatorPanel.Children.Add(indicatorPrimary);
        indicatorPanel.Children.Add(indicatorSecondary);

        var contentGrid = new Grid
        {
            Width = TileWidth,
            Height = TileHeight,
        };
        contentGrid.Children.Add(iconHost);
        contentGrid.Children.Add(indicatorPanel);

        var button = new Button
        {
            Style = _appTileStyle,
            Content = contentGrid,
            ToolTip = item.Name,
        };

        var visual = new DockTileVisual(
            item,
            button,
            iconImage,
            fallbackText,
            scale,
            lift,
            indicatorPanel,
            indicatorPrimary,
            indicatorSecondary);

        iconHost.Children.Add(visual.Badge);
        AttachInteractions(visual);

        button.MouseEnter += (_, _) =>
        {
            if (_dragging) return;
            Panel.SetZIndex(button, 1); // büyüyen simge komşularının üstünde çizilsin
            ShowHoverBand();
            AnimateTileIcon(visual, HoverScale, HoverLift, HoverAnimDuration);
        };
        button.MouseLeave += (_, _) =>
        {
            if (_dragging) return;
            Panel.SetZIndex(button, 0);
            HideHoverBandSoon();
            visual.MiddlePressed = false;
            AnimateTileIcon(visual, 1.0, 0.0, HoverAnimDuration);
        };
        button.PreviewMouseLeftButtonDown += (_, _) => AnimateTileIcon(visual, 0.95, 0.5, PressAnimDuration);
        button.PreviewMouseLeftButtonUp += (_, _) =>
        {
            if (button.IsMouseOver) AnimateTileIcon(visual, HoverScale, HoverLift, HoverAnimDuration);
            else AnimateTileIcon(visual, 1.0, 0.0, HoverAnimDuration);
        };

        button.Click += (_, _) =>
        {
            CloseContextMenu();
            InvokeSafe(() => _backend.Click(visual.Item, _monitor));
        };
        button.PreviewMouseDown += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Middle)
            {
                visual.MiddlePressed = true;
                e.Handled = true;
            }
        };
        button.PreviewMouseUp += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Middle)
            {
                bool shouldLaunch = visual.MiddlePressed && button.IsMouseOver;
                visual.MiddlePressed = false;
                if (shouldLaunch)
                {
                    CloseContextMenu();
                    InvokeSafe(() => _backend.Launch(visual.Item));
                }
                e.Handled = true;
            }
            else if (e.ChangedButton == MouseButton.Right)
            {
                OpenContextMenu(visual);
                e.Handled = true;
            }
        };

        UpdateTileIcon(visual);
        ApplyTileVisualState(visual);
        return visual;
    }

    void UpdateTileIcon(DockTileVisual visual)
    {
        var icon = SafeGetIcon(visual.Item);
        if (icon != null)
        {
            if (!ReferenceEquals(icon, visual.LastIcon))
            {
                visual.LastIcon = icon;
                visual.IconImage.Source = icon;
            }
            visual.IconImage.Visibility = Visibility.Visible;
            visual.FallbackText.Visibility = Visibility.Collapsed;
        }
        else
        {
            visual.LastIcon = null;
            visual.IconImage.Source = null;
            visual.IconImage.Visibility = Visibility.Collapsed;

            string trimmed = visual.Item.Name?.Trim() ?? "";
            if (trimmed.Length > 0)
            {
                visual.FallbackText.FontFamily = FontFamily;
                visual.FallbackText.FontSize = 14;
                visual.FallbackText.Text = char.ToUpper(trimmed[0], TrCulture).ToString();
            }
            else
            {
                visual.FallbackText.FontFamily = _iconFont ?? FontFamily;
                visual.FallbackText.FontSize = 15;
                visual.FallbackText.Text = "\uE71D";
            }
            visual.FallbackText.Visibility = Visibility.Visible;
        }
    }

    bool RefreshChip(DockTileVisual tile)
    {
        string title = "";
        var windows = _backend.Windows(tile.Item, _monitor);
        if (windows.Count > 0)
        {
            var buffer = new System.Text.StringBuilder(512);
            Win32.GetWindowText(windows[0], buffer, buffer.Capacity);
            title = buffer.ToString().Trim();
            if (string.Equals(title, tile.Item.Name, StringComparison.OrdinalIgnoreCase)) title = "";
        }

        var grid = (Grid)tile.TileButton.Content;
        if (tile.Chip == null)
        {
            tile.Chip = new Border
            {
                Height = 44, CornerRadius = new CornerRadius(14),
                VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 0, 0), // simgeyle aynı eksende
                Padding = new Thickness(6 + IconSize + 10, 0, 14, 0),
                Child = new StackPanel
                {
                    MaxWidth = 170, VerticalAlignment = VerticalAlignment.Center,
                    Children = { tile.NameText, tile.TitleText }
                }
            };
            grid.Children.Insert(0, tile.Chip);
        }
        tile.Chip.Visibility = Visibility.Visible;
        tile.Chip.Background = _settings.LightGlass ? LightHoverBrush : DarkHoverBrush;
        tile.NameText.Foreground = Foreground;
        tile.NameText.Text = tile.Item.Name;
        tile.TitleText.Foreground = _settings.LightGlass ? LightMutedForeground : DarkMutedForeground;
        tile.TitleText.Text = title;
        tile.TitleText.Visibility = title.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        tile.Chip.Measure(new Size(double.PositiveInfinity, TileHeight));
        double width = Math.Ceiling(tile.Chip.DesiredSize.Width);
        if (width == grid.Width) return false;
        tile.TileButton.Width = grid.Width = width;
        return true;
    }

    void ApplyTileVisualState(DockTileVisual visual)
    {
        bool light = _settings.LightGlass;
        var item = visual.Item;

        visual.TileButton.ToolTip = item.Running ? null : item.Name;
        System.Windows.Automation.AutomationProperties.SetName(visual.TileButton, item.Name);
        visual.FallbackText.Foreground = light ? LightForeground : DarkForeground;

        bool notch = _style == DockStyle.Notch;
        bool chip = notch && item.Running && item.Active;
        bool small = notch && !item.Running;
        var host = (Grid)visual.IconImage.Parent;
        host.Width = host.Height = visual.IconImage.Width = visual.IconImage.Height = small ? 26 : IconSize;
        host.HorizontalAlignment = chip ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        host.Margin = new Thickness(chip ? 6 : 0, small ? 10 : 5, 0, 0);
        if (chip) RefreshChip(visual);
        else
        {
            if (visual.Chip != null) visual.Chip.Visibility = Visibility.Collapsed;
            visual.TileButton.Width = ((Grid)visual.TileButton.Content).Width = small ? 34 : TileWidth;
        }

        if (!item.Running || chip)
        {
            visual.IndicatorPanel.Visibility = Visibility.Collapsed;
            return;
        }

        visual.IndicatorPanel.Visibility = Visibility.Visible;
        if (item.Active)
        {
            visual.IndicatorPrimary.Width = 14;
            visual.IndicatorPrimary.Background = light ? ActivePillLightBrush : ActivePillDarkBrush;
            visual.IndicatorSecondary.Visibility = Visibility.Collapsed;
        }
        else if (item.WindowCount > 1)
        {
            var dotBrush = light ? RunningDotLightBrush : RunningDotDarkBrush;
            visual.IndicatorPrimary.Width = 4;
            visual.IndicatorPrimary.Background = dotBrush;
            visual.IndicatorSecondary.Background = dotBrush;
            visual.IndicatorSecondary.Visibility = Visibility.Visible;
        }
        else
        {
            visual.IndicatorPrimary.Width = 4;
            visual.IndicatorPrimary.Background = light ? RunningDotLightBrush : RunningDotDarkBrush;
            visual.IndicatorSecondary.Visibility = Visibility.Collapsed;
        }
    }

    internal void SetAiStatuses(IReadOnlyDictionary<string, AiState> states)
    {
        foreach (var tile in _orderedTiles)
        {
            var badge = tile.Badge;
            AiState? next = states.TryGetValue(tile.Id, out var state) ? state : null;
            if (Equals(badge.Tag, next)) continue;
            badge.Tag = next;
            badge.BeginAnimation(OpacityProperty, null);
            badge.Visibility = next == null ? Visibility.Collapsed : Visibility.Visible;
            if (next == null) continue;
            badge.Width = badge.Height = state == AiState.Running ? 8 : 11;
            badge.Background = state switch
            {
                AiState.Waiting => Brushes.DarkOrange,
                AiState.Done => Brushes.SpringGreen,
                AiState.Error => Brushes.Tomato,
                _ => Brushes.DodgerBlue
            };
            if (state == AiState.Waiting)
            {
                var pulse = new DoubleAnimation(1, 0.55, TimeSpan.FromMilliseconds(850)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
                Timeline.SetDesiredFrameRate(pulse, 20);
                badge.BeginAnimation(OpacityProperty, pulse);
            }
        }
    }

    static void AnimateTileIcon(DockTileVisual visual, double targetScale, double targetLiftY, Duration duration)
    {
        var scaleAnim = new DoubleAnimation(targetScale, duration) { EasingFunction = EaseOut };
        var liftAnim = new DoubleAnimation(targetLiftY, duration) { EasingFunction = EaseOut };
        visual.IconScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
        visual.IconScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
        visual.IconLift.BeginAnimation(TranslateTransform.YProperty, liftAnim);
    }

    // ---------- Sağ tık cam bağlam menüsü ----------

    void OpenContextMenu(DockTileVisual visual)
    {
        ClosePreview();
        if (_dragging) return;
        if (!IsEffectivelyVisible) return;
        if (ItemContextPopup.IsOpen)
            ItemContextPopup.IsOpen = false;

        _contextMenuItem = visual.Item;
        ContextPinLabel.Text = visual.Item.Pinned ? "Dock’tan kaldır" : "Dock’a sabitle";
        ContextPinIcon.Text = visual.Item.Pinned ? "\uE77A" : "\uE718";
        ContextPinButton.Visibility = _backend.CanTogglePin(visual.Item) ? Visibility.Visible : Visibility.Collapsed;
        ContextMenuTitle.Text = string.IsNullOrWhiteSpace(visual.Item.Name) ? "Uygulama" : visual.Item.Name;

        var closeVis = visual.Item.Running ? Visibility.Visible : Visibility.Collapsed;
        ContextMenuCloseDivider.Visibility = closeVis;
        ContextCloseButton.Visibility = closeVis;

        ItemContextPopup.PlacementTarget = visual.TileButton;
        ItemContextPopup.IsOpen = true;
        _ = FillJumpListAsync(visual.Item);
    }

    async System.Threading.Tasks.Task FillJumpListAsync(DockItem item)
    {
        ContextJumpPanel.Children.Clear();
        IReadOnlyList<Native.JumpCategory> categories;
        try { categories = await _backend.JumpList(item); }
        catch (Exception) { return; }
        if (_contextMenuItem?.Id != item.Id || !ItemContextPopup.IsOpen) return;

        var muted = ContextMenuTitle.Foreground;
        foreach (var category in categories)
        {
            ContextJumpPanel.Children.Add(new TextBlock
            {
                Text = category.Title ?? "Görevler", FontSize = 11, Foreground = muted,
                TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(9, 4, 9, 2)
            });
            foreach (var task in category.Items)
            {
                var button = new Button
                {
                    Style = (Style)FindResource("GlassMenuButton"), ToolTip = task.Title,
                    Content = new TextBlock
                    {
                        Text = task.Title, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis,
                        Foreground = TextElement.GetForeground(ContextMenuBorder),
                        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(22, 0, 0, 0)
                    }
                };
                System.Windows.Automation.AutomationProperties.SetName(button, task.Title);
                button.Click += (_, _) => { CloseContextMenu(); task.Start(); };
                ContextJumpPanel.Children.Add(button);
            }
        }
        if (categories.Count > 0)
            ContextJumpPanel.Children.Add(new Border
            {
                Height = 1, Margin = new Thickness(4, 4, 4, 4), Background = ContextMenuTitleDivider.Background
            });
    }

    void CloseContextMenu()
    {
        if (ItemContextPopup.IsOpen)
            ItemContextPopup.IsOpen = false;
        _contextMenuItem = null;
    }

    CustomPopupPlacement[] PlaceContextMenuPopup(Size popupSize, Size targetSize, Point offset)
    {
        double x = Math.Round((targetSize.Width - popupSize.Width) / 2.0);
        double y = Math.Round(-popupSize.Height + 1.0);
        return new[]
        {
            new CustomPopupPlacement(new Point(x, y), PopupPrimaryAxis.Horizontal),
        };
    }

    void ItemContextPopup_Closed(object? sender, EventArgs e) => _contextMenuItem = null;

    void ContextOpen_Click(object sender, RoutedEventArgs e)
    {
        var item = _contextMenuItem;
        CloseContextMenu();
        if (item != null) InvokeSafe(() => _backend.Click(item, _monitor));
    }

    void ContextNewWindow_Click(object sender, RoutedEventArgs e)
    {
        var item = _contextMenuItem;
        CloseContextMenu();
        if (item != null) InvokeSafe(() => _backend.Launch(item));
    }

    void ContextPin_Click(object sender, RoutedEventArgs e)
    {
        var item = _contextMenuItem;
        CloseContextMenu();
        if (item != null && !_backend.TogglePin(item))
            MessageBox.Show("Sabitlenen uygulamalar kaydedilemedi.", "GlassIsland", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    void ContextClose_Click(object sender, RoutedEventArgs e)
    {
        var item = _contextMenuItem;
        CloseContextMenu();
        if (item != null) InvokeSafe(() => _backend.Close(item));
    }

    // ---------- Sol ve sağ grup düğmeleri ----------

    internal event Action? SettingsMenuRequested;
    internal event Action? SearchRequested;
    internal event Action<FrameworkElement>? StartRequested;

    void StartButton_RightClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        CloseContextMenu();
        SettingsMenuRequested?.Invoke();
    }

    void StartButton_Click(object sender, RoutedEventArgs e)
    {
        CloseContextMenu();
        StartRequested?.Invoke(StartButton);
    }

    void SearchButton_Click(object sender, RoutedEventArgs e)
    {
        CloseContextMenu();
        SearchRequested?.Invoke();
    }

    BackgroundAppsPopup? _trayPopup;

    void TrayButton_Click(object sender, RoutedEventArgs e)
    {
        CloseContextMenu();
        // İkinci tıklama kapatır (gerçek görev çubuğundaki ok gibi).
        if (_trayPopup is { IsOpen: true })
        {
            _trayPopup.IsOpen = false;
            _trayPopup = null;
            return;
        }
        var popup = _trayPopup = new BackgroundAppsPopup { PlacementTarget = TrayButton };
        ThemeTrayPopup(popup);
        popup.SettingsRequested += () => SettingsMenuRequested?.Invoke();
        popup.IsOpen = true;
    }

    void ThemeTrayPopup(BackgroundAppsPopup popup)
    {
        foreach (var key in new[] { "DockHoverBrush", "DockTooltipBg", "DockTooltipBorder", "DockTooltipFg" })
            popup.Resources[key] = Resources[key];
        if (GlassPaint.IsClear(_settings)) popup.Resources["DockTooltipBg"] = GlassPaint.ClearBacking(1);
    }

    void StatusButton_Click(object sender, RoutedEventArgs e)
    {
        CloseContextMenu();
        DockFlyout.Show(StatusButton, _settings.LightGlass, SafeGetStatus);
    }

    void ClockButton_Click(object sender, RoutedEventArgs e)
    {
        CloseContextMenu();
        // Windows'un kendi takvim ve bildirim paneli (Win+N), gerçek görev çubuğundaki saat gibi.
        SendWinChord(0x4E /* N */);
    }

    static void SendWinChord(ushort key)
    {
        // Enjekte edilmiş girdi: Windows tuşu dinleyicimiz bunu Başlat sanmaz.
        var seq = new[] { KeyInput(0x5B, 0), KeyInput(key, 0), KeyInput(key, 2), KeyInput(0x5B, 2) };
        SendInput((uint)seq.Length, seq, Marshal.SizeOf<INPUT>());
    }

    static INPUT KeyInput(ushort vk, uint flags) => new() { Type = 1, Ki = new KEYBDINPUT { Vk = vk, Flags = flags } };

    [StructLayout(LayoutKind.Sequential)]
    struct KEYBDINPUT { public ushort Vk, Scan; public uint Flags, Time; public nint Extra; }
    // INPUT birliği MOUSEINPUT boyutundadır (x64'te 32 bayt); dolgu alanı bunu sağlar.
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    struct INPUT { [FieldOffset(0)] public uint Type; [FieldOffset(8)] public KEYBDINPUT Ki; }
    [DllImport("user32.dll")] static extern uint SendInput(uint count, INPUT[] inputs, int size);

    void AppsScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (AppsScrollViewer.ScrollableWidth <= 0) return;
        AppsScrollViewer.ScrollToHorizontalOffset(AppsScrollViewer.HorizontalOffset - e.Delta * 0.6);
        e.Handled = true;
    }

    // ---------- Genişlik yay animasyonu, geometri ve pencere bölgesi ----------

    double GetCanvasWidth() => ActualWidth > 1.0 ? ActualWidth : Width;
    double GetCanvasHeight() => ActualHeight > 1.0 ? ActualHeight : Height;

    double ComputeTargetWidth()
    {
        // Grubun derinindeki bir değişiklik (gizlenen pil) ancak yerleşim turunda gruba ulaşır; yoksa eski genişlik ölçülür.
        UpdateLayout();
        var measureSize = new Size(double.PositiveInfinity, Metrics.Height);
        LeftGroupPanel.Measure(measureSize);
        RightGroupPanel.Measure(measureSize);

        double leftW = Math.Ceiling(LeftGroupPanel.DesiredSize.Width);
        double rightW = Math.Ceiling(RightGroupPanel.DesiredSize.Width);
        double appsW = _dividerIndex < 0 ? 0 : _groupDivider.Width + TileGap;
        foreach (var tile in _orderedTiles)
            appsW += tile.TileButton.Width + tile.TileButton.Margin.Right;

        double desired = Metrics.Padding * 2.0 + leftW + appsW + rightW;
        double maxW = DockGeometry.MaxDockWidthFor(GetCanvasWidth());
        double minW = Math.Min(DockGeometry.MinDockWidth, maxW);
        return Math.Clamp(desired, minW, maxW);
    }

    void SnapWidth(double width)
    {
        StopAnimation();
        _curWidth = _targetWidth = width;
        ApplyLayout(forceRegion: true);
        if (_reveal != _revealTarget && IsEffectivelyVisible) StartAnimation();
    }

    void SetTargetWidth(double targetW)
    {
        _targetWidth = targetW;
        if (Math.Abs(_targetWidth - _curWidth) < 0.35)
        {
            _curWidth = _targetWidth;
            if (_reveal == _revealTarget) StopAnimation();
            ApplyLayout(forceRegion: false);
            return;
        }
        StartAnimation();
    }

    void StartAnimation()
    {
        if (_animating) return;
        _animating = true;
        _lastFrame = TimeSpan.Zero;
        CompositionTarget.Rendering += OnRendering;
    }

    void StopAnimation()
    {
        if (!_animating) return;
        CompositionTarget.Rendering -= OnRendering;
        _animating = false;
    }

    void OnRendering(object? sender, EventArgs e)
    {
        if (!IsEffectivelyVisible)
        {
            StopAnimation();
            return;
        }

        var now = ((RenderingEventArgs)e).RenderingTime;
        double dt = _lastFrame == TimeSpan.Zero ? 1.0 / 60 : Math.Clamp((now - _lastFrame).TotalSeconds, 0, 0.1);
        if (now == _lastFrame) return;
        _lastFrame = now;

        // Ada ile aynı kare hızından bağımsız kritik sönümlü yay yumuşatması.
        double k = 1 - Math.Pow(1 - 0.22, dt * 60);
        _curWidth += (_targetWidth - _curWidth) * k;

        bool done = Math.Abs(_targetWidth - _curWidth) < 0.35;
        if (done) _curWidth = _targetWidth;

        // Kapanış açılıştan yavaş: dock göz önünden aniden kaybolmasın, tutamağa doğru süzülsün.
        double kr = _revealTarget > _reveal ? k : 1 - Math.Pow(1 - 0.09, dt * 60);
        _reveal += (_revealTarget - _reveal) * kr;
        bool revealDone = Math.Abs(_revealTarget - _reveal) < 0.004;
        if (revealDone) _reveal = _revealTarget;

        ApplyLayout(forceRegion: false);
        if (done && revealDone) StopAnimation();
    }

    void ApplyLayout(bool forceRegion)
    {
        if (!IsEffectivelyVisible)
        {
            UpdateRegion(force: true);
            return;
        }

        double canvasW = GetCanvasWidth();
        double canvasH = GetCanvasHeight();
        var layout = DockGeometry.ComputeLayout(canvasW, canvasH, _curWidth, Metrics);
        _dockBounds = new Rect(layout.DockX, layout.DockY, layout.DockWidth, layout.DockHeight);
        bool hoverBandChanged = _hoverBand is not null && _hoverBand != HoverBandBounds();
        if (_hoverBand is not null) _hoverBand = HoverBandBounds();

        // Açılma: tutamak hem genişler hem uzar, cam koyulaşır, içerik sonradan belirir.
        double t = _reveal;
        double shapeW = Metrics.HandleWidth + (layout.DockWidth - Metrics.HandleWidth) * t;
        double shapeH = HandleHeight + (layout.DockHeight - HandleHeight) * t;
        double shapeBottom = canvasH + (layout.DockY + layout.DockHeight - canvasH) * t;
        var shape = layout with
        {
            DockX = (canvasW - shapeW) / 2.0, DockY = shapeBottom - shapeH, DockWidth = shapeW, DockHeight = shapeH,
            CornerRadius = layout.CornerRadius,
        };
        var geo = _style switch
        {
            DockStyle.Notch => DockGeometry.Notch(shape, outline: false),
            // Grup kenar boşluğu karşı kapsülün iç payını ve aralığı da içerir.
            DockStyle.Islands => DockGeometry.Islands(shape,
                LeftGroupPanel.DesiredSize.Width - DockGeometry.IslandGap,
                RightGroupPanel.DesiredSize.Width - DockGeometry.IslandGap, t),
            _ => DockGeometry.BuildGeometry(shape),
        };
        double glass = 0.78 + 0.22 * t;
        ShapeFill.Opacity = glass;
        ShapeRim.Opacity = glass;
        ShapeSheen.Opacity = _sheenBase * glass;
        _currentGeometry = geo;

        ShapeFill.Data = geo;
        ShapeSheen.Data = geo;
        ShapeRim.Data = _style == DockStyle.Notch ? DockGeometry.Notch(shape, outline: true) : geo;
        // 2 px çizgiyi şekle kırpmak tam 1 px iç kenar ışığı verir (pencere bölgesi tarafından kesilmez).
        ShapeRim.Clip = geo;

        Canvas.SetLeft(DockContainer, layout.DockX);
        Canvas.SetTop(DockContainer, layout.DockY);
        DockContainer.Width = layout.DockWidth;
        DockContainer.Height = layout.DockHeight;
        // Yanlardan kırp (genişlik animasyonu), üstten büyüyen simge taşabilsin.
        DockContainer.Clip = t >= 0.999
            ? new RectangleGeometry(new Rect(0, -HoverOverflow, layout.DockWidth, layout.DockHeight + HoverOverflow))
            : new GeometryGroup { Children = { geo }, Transform = new TranslateTransform(-layout.DockX, -layout.DockY) };
        DockContainer.Opacity = Math.Clamp((t - 0.35) / 0.45, 0.0, 1.0);
        DockContainer.IsHitTestVisible = t >= 0.6;

        UpdateRegion(force: forceRegion || _style == DockStyle.Islands || hoverBandChanged);
    }

    /// <summary>Büyüyen simge taşabilsin diye bölgeyi dock boyunca yukarı genişletir; tek simgelik bant, küçülen komşuyu üstten keserdi.</summary>
    void ShowHoverBand()
    {
        _hoverBandOff?.Stop();
        var band = HoverBandBounds();
        if (_hoverBand == band) return;
        _hoverBand = band;
        UpdateRegion(force: true);
    }

    Rect HoverBandBounds() => new(_dockBounds.X, _dockBounds.Y - HoverOverflow, _dockBounds.Width,
        _style == DockStyle.Islands ? HoverOverflow : HoverOverflow + _dockBounds.Height);

    // Küçülme animasyonu bitene kadar taşma alanı açık kalsın.
    void HideHoverBandSoon()
    {
        _hoverBandOff ??= new DispatcherTimer(TimeSpan.FromMilliseconds(220), DispatcherPriority.Normal, (_, _) =>
        {
            _hoverBandOff!.Stop();
            _hoverBand = null;
            UpdateRegion(force: true);
        }, Dispatcher);
        _hoverBandOff.Stop();
        _hoverBandOff.Start();
    }

    void UpdateRegion(bool force = false)
    {
        if (_hwnd == IntPtr.Zero) return;

        var target = PresentationSource.FromVisual(this)?.CompositionTarget;
        double scaleX = target?.TransformToDevice.M11 ?? 1.0;
        double scaleY = target?.TransformToDevice.M22 ?? 1.0;

        bool visible = IsEffectivelyVisible;
        double canvasW = Math.Round(GetCanvasWidth(), 1);
        double canvasH = Math.Round(GetCanvasHeight(), 1);
        double dockW = visible ? Math.Round(_curWidth, 1) + Math.Round(_reveal, 3) * 10000 : 0.0;

        var key = (visible, canvasW, canvasH, dockW, scaleX, scaleY);
        if (!force && _lastRegionKey == key) return;
        _lastRegionKey = key;

        if (!visible)
        {
            Glass.SetGeometryRegion(_hwnd, EmptyGeometry, scaleX, scaleY, new Rect(0, 0, 0, 0));
            return;
        }

        if (_currentGeometry == null) return;
        Glass.SetGeometryRegion(_hwnd, _currentGeometry, scaleX, scaleY, _reveal >= 0.999 ? _hoverBand : null);
    }

    // ---------- Güvenli arka uç yardımcıları ----------

    IReadOnlyList<DockItem> SafeGetItems()
    {
        try { return _backend.Items(_monitor) ?? Array.Empty<DockItem>(); }
        catch { return Array.Empty<DockItem>(); }
    }

    ImageSource? SafeGetIcon(DockItem item)
    {
        try { return _backend.Icon(item); }
        catch { return null; }
    }

    DockStatus SafeGetStatus()
    {
        try { return _backend.Status(); }
        catch { return NoStatus; }
    }

    static readonly DockStatus NoStatus = new(0, false, false, false, null, false);

    static void InvokeSafe(Action action)
    {
        try { action(); }
        catch { /* Arka uç hatası arayüzü durdurmasın. */ }
    }

    static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    static PathGeometry FrozenEmptyGeometry()
    {
        var g = new PathGeometry();
        g.Freeze();
        return g;
    }

    static CubicEase FrozenEase()
    {
        var e = new CubicEase { EasingMode = EasingMode.EaseOut };
        e.Freeze();
        return e;
    }
}
