using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GlassIsland.App.Launcher;
using GlassIsland.App.Native;
using GlassIsland.Core;

namespace GlassIsland.App;

/// <summary>
/// Ctrl+Space ile açılan merkezî GlassIsland başlatıcısı:
/// saat/tarih başlığı, uygulama ve açık pencere araması, sık kullanılanlar ve canlı araç takımı.
/// </summary>
public partial class LauncherWindow : Window
{
    const double PanelWidth = 600.0;
    const double PanelRadius = 22.0;
    const double MinPanelHeight = 148.0;
    const double DefaultMaxPanelHeight = 580.0;
    const int MaxResults = 8;
    const int MaxPinned = 8;
    const int MaxLimitRings = 4;

    static readonly CultureInfo TrCulture = CultureInfo.GetCultureInfo("tr-TR");

    // Koyu / açık cam paleti (ada ile uyumlu)
    static readonly SolidColorBrush DarkAcrylicFill = Frozen(Color.FromArgb(0xE6, 0x0E, 0x0F, 0x14));
    static readonly SolidColorBrush DarkOpaqueFill = Frozen(Color.FromArgb(0xFA, 0x0E, 0x0F, 0x14));
    static readonly SolidColorBrush LightAcrylicFill = Frozen(Color.FromArgb(0xE0, 0xF4, 0xF6, 0xFA));
    static readonly SolidColorBrush LightOpaqueFill = Frozen(Color.FromArgb(0xF5, 0xF4, 0xF6, 0xFA));

    static readonly SolidColorBrush DarkForeground = Frozen(Color.FromRgb(0xF5, 0xF7, 0xFF));
    static readonly SolidColorBrush LightForeground = Frozen(Color.FromRgb(0x14, 0x16, 0x1C));
    static readonly SolidColorBrush DarkMutedForeground = Frozen(Color.FromArgb(0x9E, 0xF5, 0xF7, 0xFF));
    static readonly SolidColorBrush LightMutedForeground = Frozen(Color.FromArgb(0x8C, 0x14, 0x16, 0x1C));
    static readonly SolidColorBrush DarkSubtleForeground = Frozen(Color.FromArgb(0x66, 0xF5, 0xF7, 0xFF));
    static readonly SolidColorBrush LightSubtleForeground = Frozen(Color.FromArgb(0x66, 0x14, 0x16, 0x1C));

    static readonly SolidColorBrush DarkAccentBrush = Frozen(Color.FromRgb(0xFF, 0x5C, 0x7A));
    static readonly SolidColorBrush LightAccentBrush = Frozen(Color.FromRgb(0xD6, 0x3B, 0x5B));
    static readonly SolidColorBrush DangerBrush = Frozen(Color.FromRgb(0xFF, 0x7A, 0x7A));

    static readonly SolidColorBrush DarkSearchFill = Frozen(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush LightSearchFill = Frozen(Color.FromArgb(0x16, 0x14, 0x16, 0x1C));
    static readonly SolidColorBrush DarkSearchBorder = Frozen(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush LightSearchBorder = Frozen(Color.FromArgb(0x20, 0x14, 0x16, 0x1C));
    static readonly SolidColorBrush DarkSearchFocusBorder = Frozen(Color.FromArgb(0x48, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush LightSearchFocusBorder = Frozen(Color.FromArgb(0x42, 0x14, 0x16, 0x1C));

    static readonly SolidColorBrush DarkCardFill = Frozen(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush LightCardFill = Frozen(Color.FromArgb(0x11, 0x14, 0x16, 0x1C));
    static readonly SolidColorBrush DarkCardBorder = Frozen(Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush LightCardBorder = Frozen(Color.FromArgb(0x18, 0x14, 0x16, 0x1C));

    static readonly SolidColorBrush DarkChipFill = Frozen(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush LightChipFill = Frozen(Color.FromArgb(0x14, 0x14, 0x16, 0x1C));
    static readonly SolidColorBrush DarkWindowChipFill = Frozen(Color.FromArgb(0x26, 0x8F, 0xB8, 0xFF));
    static readonly SolidColorBrush LightWindowChipFill = Frozen(Color.FromArgb(0x1E, 0x2B, 0x64, 0xC8));
    static readonly SolidColorBrush DarkWindowChipFg = Frozen(Color.FromRgb(0xA6, 0xC8, 0xFF));
    static readonly SolidColorBrush LightWindowChipFg = Frozen(Color.FromRgb(0x26, 0x58, 0xB4));

    static readonly SolidColorBrush DarkRowSelectedFill = Frozen(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush LightRowSelectedFill = Frozen(Color.FromArgb(0x1B, 0x14, 0x16, 0x1C));
    static readonly SolidColorBrush DarkRowSelectedBorder = Frozen(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush LightRowSelectedBorder = Frozen(Color.FromArgb(0x26, 0x14, 0x16, 0x1C));

    static readonly SolidColorBrush DarkIconWellFill = Frozen(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush LightIconWellFill = Frozen(Color.FromArgb(0x12, 0x14, 0x16, 0x1C));
    static readonly SolidColorBrush DarkDividerBrush = Frozen(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush LightDividerBrush = Frozen(Color.FromArgb(0x1C, 0x14, 0x16, 0x1C));

    static readonly SolidColorBrush BarTrackDarkBrush = Frozen(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush BarTrackLightBrush = Frozen(Color.FromArgb(0x26, 0x14, 0x16, 0x1C));
    static readonly SolidColorBrush BarFillDarkBrush = Frozen(Color.FromRgb(0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush BarFillLightBrush = Frozen(Color.FromArgb(0xD9, 0x14, 0x16, 0x1C));

    static readonly SolidColorBrush DarkArtPlaceholder = Frozen(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush LightArtPlaceholder = Frozen(Color.FromArgb(0x1A, 0x14, 0x16, 0x1C));

    sealed record ResultRowVisual(
        LauncherItem Item,
        Border Root,
        Border AccentBar,
        Border IconWell,
        TextBlock? FallbackGlyph,
        TextBlock NameText,
        TextBlock? DetailText,
        Border KindChip,
        TextBlock KindText);

    sealed record PinnedTileVisual(LauncherItem Item, Button Tile, TextBlock? FallbackGlyph);
    sealed record RingVisual(string Source, StackPanel Root, LimitRing Ring, TextBlock Label);

    readonly IslandWindow _island;
    readonly ILauncherBackend _backend;
    AppSettings _settings;
    IntPtr _hwnd;

    readonly Brush? _darkRimBrush;
    readonly Brush? _lightRimBrush;
    readonly FontFamily? _iconFont;
    readonly Style? _pinnedTileStyle;

    readonly DispatcherTimer _pollTimer;
    readonly DispatcherTimer _searchTimer;
    readonly DispatcherTimer _mediaSyncTimer;

    readonly List<LauncherItem> _results = new();
    readonly List<ResultRowVisual> _resultVisuals = new();
    readonly List<PinnedTileVisual> _pinnedVisuals = new();
    readonly List<RingVisual> _ringVisuals = new();

    int _selectedIndex = -1;
    bool _inSearchMode;
    bool _opening;
    bool _suppressTextChanged;
    bool _animating;
    bool _hasPinned;
    bool _hasLiveWidgets;

    double _curH = 220.0;
    double _targetH = 220.0;
    double _maxPanelHeight = DefaultMaxPanelHeight;
    TimeSpan _lastFrame;

    string? _lastMinuteKey;
    string? _lastSystemSignature;
    BitmapSource? _lastArtwork;
    PathGeometry? _currentGeometry;
    (double H, double ScaleX, double ScaleY)? _lastRegionKey;

    public LauncherWindow(IslandWindow island, AppSettings settings, ILauncherBackend backend)
    {
        _island = island;
        _settings = settings;
        _backend = backend;
        InitializeComponent();

        _darkRimBrush = ShapeRim.Stroke;
        _lightRimBrush = TryFindResource("GlassRimBrushLight") as Brush ?? _darkRimBrush;
        _iconFont = TryFindResource("IconFont") as FontFamily;
        _pinnedTileStyle = TryFindResource("LauncherPinnedTileButton") as Style;

        SourceInitialized += OnSourceInitialized;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

        _pollTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => OnPollTick(), Dispatcher);

        _searchTimer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(60),
        };
        _searchTimer.Tick += (_, _) =>
        {
            _searchTimer.Stop();
            ExecuteSearch(SearchBox.Text.Trim());
        };

        _mediaSyncTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(200),
        };
        _mediaSyncTimer.Tick += (_, _) =>
        {
            _mediaSyncTimer.Stop();
            if (IsVisible) RefreshLiveWidgets(updateHeight: true);
        };

        ApplyTheme();
    }

    protected override void OnClosed(EventArgs e)
    {
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _pollTimer.Stop();
        _searchTimer.Stop();
        _mediaSyncTimer.Stop();
        StopAnimation();
        base.OnClosed(e);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        PositionWindow();
    }

    void OnDisplaySettingsChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(PositionWindow);

    void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        if (HwndSource.FromHwnd(_hwnd) is { } src)
            src.CompositionTarget.BackgroundColor = Colors.Transparent;
        PrepareFocusableGlassWindow(_hwnd);
        PositionWindow();
        ApplyTheme();
        ApplyHeight(forceRegion: true);
    }

    static void PrepareFocusableGlassWindow(IntPtr hwnd)
    {
        // Adayla aynı saydam cam hazırlığı; ancak klavye odağı alabilmesi için WS_EX_NOACTIVATE eklenmez.
        var ex = Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE).ToInt64();
        Win32.SetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE, new IntPtr((ex | Win32.WS_EX_TOOLWINDOW) & ~Win32.WS_EX_NOACTIVATE));
        Glass.EnableTransparency(hwnd);
    }

    void PositionWindow()
    {
        var cursor = System.Windows.Forms.Cursor.Position;
        var work = System.Windows.Forms.Screen.FromPoint(cursor).WorkingArea;
        double scale = Win32.GetDpiForMonitor(Win32.MonitorFromPoint(cursor, 2), 0, out uint dpi, out _) == 0
            ? dpi / 96.0 : VisualTreeHelper.GetDpi(this).DpiScaleX;
        int left = work.Left + (int)Math.Round((work.Width - PanelWidth * scale) / 2);
        int top = work.Top + (int)Math.Max(12 * scale, Math.Round(work.Height * 0.22));
        _maxPanelHeight = Math.Clamp((work.Bottom - top) / scale - 16, MinPanelHeight, Math.Min(DefaultMaxPanelHeight, Height));
        if (_hwnd != IntPtr.Zero)
            Win32.SetWindowPos(_hwnd, 0, left, top, 0, 0, 0x15 /* NOSIZE | NOZORDER | NOACTIVATE */);
        UpdateRegion(force: true);
    }

    // ---------- Dış API (sabit imzalar) ----------

    /// <summary>Kısayol: kapalıysa açar ve odaklar, açıksa kapatır.</summary>
    public void Toggle()
    {
        if (IsVisible) HideLauncher();
        else OpenLauncher();
    }

    public void ApplySettings(AppSettings settings)
    {
        _settings = settings;
        _lastSystemSignature = null;
        ApplyTheme();
        if (IsVisible)
        {
            RefreshLiveWidgets(updateHeight: false);
            UpdateResultSelectionVisuals();
            UpdatePinnedTileTheme();
        }
    }

    // ---------- Açılış / Kapanış ----------

    void OpenLauncher()
    {
        _opening = true;
        try
        {
            try { _backend.Refresh(); }
            catch { /* Arka uç hatası açılışı durdurmasın. */ }

            ResetQueryState(updateHeight: false);
            PositionWindow();
            RefreshClock(force: true);
            RefreshPinned();
            RefreshWorkspaces();
            RefreshLiveWidgets(updateHeight: false);

            double targetH = ComputeTargetHeight();
            _curH = Math.Max(MinPanelHeight, targetH - 20.0);
            _targetH = targetH;
            ApplyHeight(forceRegion: true);

            RootCanvas.BeginAnimation(OpacityProperty, null);
            RootCanvas.Opacity = 0;

            Show();
            ForceActivateWindow();

            RootCanvas.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(130))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            });

            SetTargetHeight(targetH);
            _pollTimer.Start();

            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (!IsVisible) return;
                FocusSearchBox();
            });
        }
        finally
        {
            _opening = false;
        }
    }

    void HideLauncher()
    {
        if (!IsVisible) return;
        _pollTimer.Stop();
        _searchTimer.Stop();
        _mediaSyncTimer.Stop();
        StopAnimation();
        RootCanvas.BeginAnimation(OpacityProperty, null);
        RootCanvas.Opacity = 1;
        ResetQueryState(updateHeight: false);
        Hide();
    }

    void ForceActivateWindow()
    {
        Activate();
        if (_hwnd == IntPtr.Zero) return;
        var fg = Win32.GetForegroundWindow();
        if (fg == _hwnd) return;

        uint current = Win32.GetCurrentThreadId();
        uint foreground = fg != IntPtr.Zero ? Win32.GetWindowThreadProcessId(fg, IntPtr.Zero) : 0;
        bool attached = foreground != 0 && current != foreground && Win32.AttachThreadInput(current, foreground, true);
        try
        {
            Win32.SetForegroundWindow(_hwnd);
        }
        finally
        {
            if (attached) Win32.AttachThreadInput(current, foreground, false);
        }
        Activate();
    }

    void FocusSearchBox()
    {
        SearchBox.Focus();
        Keyboard.Focus(SearchBox);
        SearchBox.CaretIndex = SearchBox.Text.Length;
    }

    void Window_Deactivated(object? sender, EventArgs e)
    {
        if (_opening || !IsVisible) return;
        HideLauncher();
    }

    // ---------- Tema (koyu / açık cam) ----------

    void ApplyTheme()
    {
        bool light = _settings.LightGlass;
        var primaryFg = light ? LightForeground : DarkForeground;
        var mutedFg = light ? LightMutedForeground : DarkMutedForeground;
        var subtleFg = light ? LightSubtleForeground : DarkSubtleForeground;
        var accentFg = light ? LightAccentBrush : DarkAccentBrush;
        var cardFill = light ? LightCardFill : DarkCardFill;
        var cardBorder = light ? LightCardBorder : DarkCardBorder;
        var divider = light ? LightDividerBrush : DarkDividerBrush;

        Foreground = primaryFg;
        ShapeFill.Fill = GlassPaint.Fill(_settings, GlassPaint.SurfaceAlpha(_settings)) ?? (_settings.Acrylic
            ? (light ? LightAcrylicFill : DarkAcrylicFill)
            : (light ? LightOpaqueFill : DarkOpaqueFill));
        ShapeSheen.Opacity = GlassPaint.IsClear(_settings) ? 0 : light ? 0.45 : 1.0;
        ShapeRim.Stroke = GlassPaint.Rim(_settings) ?? (light ? _lightRimBrush : _darkRimBrush);
        RootCanvas.Effect = ContentStack.Effect = GlassPaint.TextShadow(_settings);

        WeekdayText.Foreground = GlassPaint.LightAccent(_settings) ?? accentFg;
        DateText.Foreground = mutedFg;

        SearchBorder.Background = light ? LightSearchFill : DarkSearchFill;
        UpdateSearchBorderFocusVisual();
        SearchIcon.Foreground = mutedFg;
        SearchPlaceholder.Foreground = subtleFg;
        SearchBox.CaretBrush = accentFg;
        EnterHintChip.Background = light ? LightChipFill : DarkChipFill;
        EnterHintText.Foreground = mutedFg;

        ResultsDivider.Background = divider;
        EmptyResultsIcon.Foreground = subtleFg;
        EmptyResultsText.Foreground = mutedFg;

        PinnedHeader.Foreground = subtleFg;
        WorkspaceHeader.Foreground = subtleFg;
        SystemCardHeader.Foreground = subtleFg;
        LimitsCardHeader.Foreground = subtleFg;

        SystemCard.Background = cardFill;
        SystemCard.BorderBrush = cardBorder;
        MediaCard.Background = cardFill;
        MediaCard.BorderBrush = cardBorder;
        LimitsCard.Background = cardFill;
        LimitsCard.BorderBrush = cardBorder;

        CpuTitleText.Foreground = mutedFg;
        RamTitleText.Foreground = mutedFg;
        MediaArtistText.Foreground = mutedFg;
        MediaArtFrame.Background = light ? LightArtPlaceholder : DarkArtPlaceholder;

        UpdatePinnedTileTheme();
        UpdateResultSelectionVisuals();
    }

    void UpdateSearchBorderFocusVisual()
    {
        bool light = _settings.LightGlass;
        bool focused = SearchBox.IsKeyboardFocused;
        SearchBorder.BorderBrush = focused
            ? (light ? LightSearchFocusBorder : DarkSearchFocusBorder)
            : (light ? LightSearchBorder : DarkSearchBorder);
    }

    // ---------- Saat ve canlı araç takımı (1 sn zamanlayıcı) ----------

    void OnPollTick()
    {
        if (!IsVisible)
        {
            _pollTimer.Stop();
            return;
        }

        RefreshClock(force: false);
        if (!_inSearchMode)
            RefreshLiveWidgets(updateHeight: true);
    }

    void RefreshClock(bool force)
    {
        var localNow = DateTime.Now;
        string minuteKey = $"{localNow.Year}-{localNow.DayOfYear}-{localNow.Hour}:{localNow.Minute}";
        if (!force && minuteKey == _lastMinuteKey) return;
        _lastMinuteKey = minuteKey;

        ClockText.Text = localNow.ToString("HH:mm", TrCulture);
        WeekdayText.Text = CapitalizeTr(localNow.ToString("dddd", TrCulture));
        DateText.Text = FormatTurkishDate(localNow);
    }

    static string FormatTurkishDate(DateTime localNow)
    {
        string day = localNow.Day.ToString(CultureInfo.InvariantCulture);
        string month = CapitalizeTr(localNow.ToString("MMMM", TrCulture));
        return $"{day} {month}";
    }

    static string CapitalizeTr(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        return char.ToUpper(text[0], TrCulture) + text.Substring(1);
    }

    void RefreshPinned()
    {
        IReadOnlyList<LauncherItem> items;
        try { items = _backend.Pinned(MaxPinned) ?? Array.Empty<LauncherItem>(); }
        catch { items = Array.Empty<LauncherItem>(); }

        _pinnedVisuals.Clear();
        PinnedPanel.Children.Clear();

        int count = Math.Min(items.Count, MaxPinned);
        _hasPinned = count > 0;
        PinnedSection.Visibility = _hasPinned ? Visibility.Visible : Visibility.Collapsed;

        bool light = _settings.LightGlass;
        var tileFill = light ? LightCardFill : DarkCardFill;
        var tileBorder = light ? LightCardBorder : DarkCardBorder;
        var glyphFg = light ? LightMutedForeground : DarkMutedForeground;

        for (int i = 0; i < count; i++)
        {
            var item = items[i];
            ImageSource? icon = SafeIcon(item);

            FrameworkElement content;
            TextBlock? fallbackGlyph = null;
            if (icon != null)
            {
                var img = new Image
                {
                    Source = icon,
                    Width = 24,
                    Height = 24,
                    Stretch = Stretch.Uniform,
                };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                content = img;
            }
            else
            {
                fallbackGlyph = new TextBlock
                {
                    FontFamily = _iconFont ?? FontFamily,
                    Text = _backend.Glyph(item),
                    FontSize = 17,
                    Foreground = glyphFg,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                content = fallbackGlyph;
            }

            var btn = new Button
            {
                Style = _pinnedTileStyle,
                Background = tileFill,
                BorderBrush = tileBorder,
                ToolTip = item.Name,
                Margin = new Thickness(0, 0, i == count - 1 ? 0 : 10, 0),
                Content = content,
            };

            var captured = item;
            btn.Click += (_, _) => ActivateItem(captured);
            var remove = new MenuItem { Header = "Sık kullanılanlardan kaldır" };
            remove.Click += (_, _) =>
            {
                try { _backend.RemovePinned(captured); } catch { }
                RefreshPinned();
                Keyboard.Focus(SearchBox);
            };
            AttachJumpMenu(btn, captured, remove);
            System.Windows.Automation.AutomationProperties.SetName(btn, captured.Name);

            _pinnedVisuals.Add(new PinnedTileVisual(item, btn, fallbackGlyph));
            PinnedPanel.Children.Add(btn);
        }

        UpdateWidgetsAreaVisibility();
    }

    void RefreshWorkspaces()
    {
        WorkspacePanel.Children.Clear();
        foreach (var item in _backend.Workspaces)
            WorkspacePanel.Children.Add(WorkspaceChip(_backend.Glyph(item), item.Name, item.Detail, () => ActivateItem(item)));
        WorkspacePanel.Children.Add(WorkspaceChip("\uE710", "Pencereleri kaydet", "Açık pencerelerin yerini yeni bir düzen olarak kaydet", () =>
        {
            // Ad arama kutusunda yazılır: "düzen Ders" + Enter.
            SearchBox.Text = "düzen ";
            FocusSearchBox();
        }));
    }

    Border WorkspaceChip(string glyph, string text, string? toolTip, Action click)
    {
        bool light = _settings.LightGlass;
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(new TextBlock { Text = glyph, FontFamily = _iconFont ?? FontFamily, FontSize = 12, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 0) });
        content.Children.Add(new TextBlock { Text = text, FontSize = 12.5, MaxWidth = 160, TextTrimming = TextTrimming.CharacterEllipsis });
        var chip = new Border
        {
            CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(11, 6, 12, 6), Margin = new Thickness(0, 0, 6, 6),
            Background = light ? LightCardFill : DarkCardFill, BorderBrush = light ? LightCardBorder : DarkCardBorder,
            Cursor = Cursors.Hand, ToolTip = toolTip, Child = content,
        };
        chip.MouseEnter += (_, _) => chip.Background = light ? LightRowSelectedFill : DarkRowSelectedFill;
        chip.MouseLeave += (_, _) => chip.Background = light ? LightCardFill : DarkCardFill;
        chip.MouseLeftButtonUp += (_, e) => { e.Handled = true; click(); };
        System.Windows.Automation.AutomationProperties.SetName(chip, text);
        return chip;
    }

    void UpdatePinnedTileTheme()
    {
        bool light = _settings.LightGlass;
        var tileFill = light ? LightCardFill : DarkCardFill;
        var tileBorder = light ? LightCardBorder : DarkCardBorder;
        var glyphFg = light ? LightMutedForeground : DarkMutedForeground;

        for (int i = 0; i < _pinnedVisuals.Count; i++)
        {
            var vis = _pinnedVisuals[i];
            vis.Tile.Background = tileFill;
            vis.Tile.BorderBrush = tileBorder;
            if (vis.FallbackGlyph != null)
                vis.FallbackGlyph.Foreground = glyphFg;
        }
    }

    void RefreshLiveWidgets(bool updateHeight)
    {
        var now = DateTime.UtcNow;
        var view = _island.Machine.Current(now);

        bool hasSystem = RefreshSystemStats(view.System);
        bool hasMedia = RefreshMedia(view.Media ?? view.Secondary?.Media);
        bool hasLimits = RefreshLimits(view, now);

        _hasLiveWidgets = hasSystem || hasMedia || hasLimits;
        LiveWidgetsGrid.Visibility = _hasLiveWidgets ? Visibility.Visible : Visibility.Collapsed;

        // Görünür kartlara göre sütun oranlarını dengeli paylaştır.
        if (_hasLiveWidgets)
        {
            if (hasSystem && hasMedia && hasLimits)
            {
                SysCol.Width = new GridLength(138);
                Gap1Col.Width = new GridLength(8);
                MediaCol.Width = new GridLength(1, GridUnitType.Star);
                Gap2Col.Width = new GridLength(8);
                LimitsCol.Width = GridLength.Auto;
                LimitsCard.MinWidth = 0;
            }
            else if (hasSystem && hasMedia)
            {
                SysCol.Width = new GridLength(160);
                Gap1Col.Width = new GridLength(8);
                MediaCol.Width = new GridLength(1, GridUnitType.Star);
                Gap2Col.Width = new GridLength(0);
                LimitsCol.Width = new GridLength(0);
            }
            else if (hasSystem && hasLimits)
            {
                SysCol.Width = new GridLength(1, GridUnitType.Star);
                Gap1Col.Width = new GridLength(8);
                MediaCol.Width = new GridLength(0);
                Gap2Col.Width = new GridLength(0);
                LimitsCol.Width = GridLength.Auto;
                LimitsCard.MinWidth = 156;
            }
            else if (hasMedia && hasLimits)
            {
                SysCol.Width = new GridLength(0);
                Gap1Col.Width = new GridLength(0);
                MediaCol.Width = new GridLength(1, GridUnitType.Star);
                Gap2Col.Width = new GridLength(8);
                LimitsCol.Width = GridLength.Auto;
                LimitsCard.MinWidth = 148;
            }
            else if (hasSystem)
            {
                SysCol.Width = new GridLength(1, GridUnitType.Star);
                Gap1Col.Width = new GridLength(0);
                MediaCol.Width = new GridLength(0);
                Gap2Col.Width = new GridLength(0);
                LimitsCol.Width = new GridLength(0);
            }
            else if (hasMedia)
            {
                SysCol.Width = new GridLength(0);
                Gap1Col.Width = new GridLength(0);
                MediaCol.Width = new GridLength(1, GridUnitType.Star);
                Gap2Col.Width = new GridLength(0);
                LimitsCol.Width = new GridLength(0);
            }
            else
            {
                SysCol.Width = new GridLength(0);
                Gap1Col.Width = new GridLength(0);
                MediaCol.Width = new GridLength(0);
                Gap2Col.Width = new GridLength(0);
                LimitsCol.Width = new GridLength(1, GridUnitType.Star);
                LimitsCard.MinWidth = 0;
            }
        }

        UpdateWidgetsAreaVisibility();
        if (updateHeight && !_inSearchMode)
            UpdateTargetHeight();
    }

    void UpdateWidgetsAreaVisibility()
    {
        PinnedSection.Margin = _hasLiveWidgets ? new Thickness(0, 0, 0, 10) : new Thickness(0);
        if (_inSearchMode)
        {
            WidgetsArea.Visibility = Visibility.Collapsed;
            ResultsContainer.Visibility = Visibility.Visible;
        }
        else
        {
            ResultsContainer.Visibility = Visibility.Collapsed;
            WidgetsArea.Visibility = Visibility.Visible;
        }
    }

    bool RefreshSystemStats(SystemStats? stats)
    {
        if (stats == null)
        {
            SystemCard.Visibility = Visibility.Collapsed;
            _lastSystemSignature = null;
            return false;
        }

        double cpu = Math.Clamp(stats.CpuPercent, 0, 100);
        double ram = Math.Clamp(stats.MemoryPercent, 0, 100);
        int cpuInt = (int)Math.Round(cpu);
        int ramInt = (int)Math.Round(ram);
        string usedGb = stats.MemoryUsedGb.ToString("0.#", CultureInfo.InvariantCulture);
        string totalGb = stats.MemoryTotalGb.ToString("0.#", CultureInfo.InvariantCulture);
        bool light = _settings.LightGlass;

        SystemCard.Visibility = Visibility.Visible;

        string sig = $"{(light ? 'L' : 'D')}|{cpuInt}|{ramInt}|{usedGb}|{totalGb}";
        if (sig == _lastSystemSignature) return true;
        _lastSystemSignature = sig;

        var trackBrush = light ? BarTrackLightBrush : BarTrackDarkBrush;
        var normalFill = light ? BarFillLightBrush : BarFillDarkBrush;
        var normalFg = light ? LightForeground : DarkForeground;

        CpuTrackBg.Background = trackBrush;
        CpuBarFill.Background = cpu >= 85.0 ? DangerBrush : normalFill;
        CpuValueText.Foreground = cpu >= 85.0 ? DangerBrush : normalFg;
        CpuValueText.Text = $"%{cpuInt}";
        SetBarPercent(CpuFillCol, CpuRemCol, cpu);

        RamTrackBg.Background = trackBrush;
        RamBarFill.Background = ram >= 85.0 ? DangerBrush : normalFill;
        RamValueText.Foreground = ram >= 85.0 ? DangerBrush : normalFg;
        RamValueText.Text = $"%{ramInt}";
        RamRow.ToolTip = $"{usedGb} / {totalGb} GB";
        SetBarPercent(RamFillCol, RamRemCol, ram);

        return true;
    }

    static void SetBarPercent(ColumnDefinition fillCol, ColumnDefinition remCol, double percent)
    {
        double clamped = Math.Clamp(percent, 0, 100);
        fillCol.Width = clamped <= 0.1
            ? new GridLength(0, GridUnitType.Pixel)
            : new GridLength(clamped, GridUnitType.Star);
        remCol.Width = clamped >= 99.9
            ? new GridLength(0, GridUnitType.Pixel)
            : new GridLength(100.0 - clamped, GridUnitType.Star);
    }

    bool RefreshMedia(MediaInfo? media)
    {
        if (media == null)
        {
            MediaCard.Visibility = Visibility.Collapsed;
            return false;
        }

        MediaCard.Visibility = Visibility.Visible;
        MediaTitleText.Text = string.IsNullOrWhiteSpace(media.Title) ? "Bilinmeyen parça" : media.Title;

        if (string.IsNullOrWhiteSpace(media.Artist))
        {
            MediaArtistText.Text = "";
            MediaArtistText.Visibility = Visibility.Collapsed;
        }
        else
        {
            MediaArtistText.Text = media.Artist;
            MediaArtistText.Visibility = Visibility.Visible;
        }

        MediaPlayPauseBtn.Content = media.IsPlaying ? "\uE769" : "\uE768";
        MediaPlayPauseBtn.ToolTip = media.IsPlaying ? "Duraklat" : "Oynat";

        var art = _island.Artwork;
        if (!ReferenceEquals(art, _lastArtwork))
        {
            _lastArtwork = art;
            MediaArtBorder.Background = art == null
                ? null
                : new ImageBrush(art) { Stretch = Stretch.UniformToFill };
            MediaArtFallbackIcon.Visibility = art == null ? Visibility.Visible : Visibility.Collapsed;
        }

        return true;
    }

    bool RefreshLimits(IslandView view, DateTime now)
    {
        var table = CostTable.Build(view.Limits, view.Usage, UsagePeriod.Today);
        int count = Math.Min(table.Rows.Count, MaxLimitRings);
        if (count == 0)
        {
            if (_ringVisuals.Count > 0)
            {
                _ringVisuals.Clear();
                LimitsRingsPanel.Children.Clear();
            }
            LimitsCard.Visibility = Visibility.Collapsed;
            return false;
        }

        LimitsCard.Visibility = Visibility.Visible;

        if (!RingSourcesMatch(table.Rows, count))
            RebuildRingVisuals(table.Rows, count);

        var normalFg = _settings.LightGlass ? LightForeground : DarkForeground;
        for (int i = 0; i < count; i++)
        {
            var row = table.Rows[i];
            var vis = _ringVisuals[i];
            vis.Ring.UpdateRemainingWithIcon(row.Source, row.RemainingPercent, _settings.LightGlass);
            vis.Label.Text = row.RemainingPercent is double rem
                ? LimitFormatter.Percent(rem)
                : TokenFormatter.Compact(row.Tokens);
            vis.Label.Foreground = (row.RemainingPercent is double r && r <= 10.0) ? DangerBrush : normalFg;
            vis.Root.ToolTip = BuildLimitToolTip(row, now);
        }

        return true;
    }

    bool RingSourcesMatch(IReadOnlyList<CostRow> rows, int count)
    {
        if (_ringVisuals.Count != count) return false;
        for (int i = 0; i < count; i++)
        {
            if (!string.Equals(_ringVisuals[i].Source, rows[i].Source, StringComparison.OrdinalIgnoreCase))
                return false;
        }
        return true;
    }

    void RebuildRingVisuals(IReadOnlyList<CostRow> rows, int count)
    {
        _ringVisuals.Clear();
        LimitsRingsPanel.Children.Clear();

        for (int i = 0; i < count; i++)
        {
            string source = rows[i].Source;
            var ring = new LimitRing(30, 2.8)
            {
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            var label = new TextBlock
            {
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 3, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            var root = new StackPanel
            {
                Orientation = Orientation.Vertical,
                Width = 40,
                Margin = new Thickness(i == 0 ? 0 : 4, 0, 0, 0),
                Background = Brushes.Transparent,
            };
            root.Children.Add(ring);
            root.Children.Add(label);

            _ringVisuals.Add(new RingVisual(source, root, ring, label));
            LimitsRingsPanel.Children.Add(root);
        }
    }

    string BuildLimitToolTip(CostRow row, DateTime now)
    {
        string head = row.RemainingPercent is double rem
            ? $"{row.Source} · Kalan {LimitFormatter.Percent(rem)}"
            : $"{row.Source} · {UsageFormatter.PeriodName(UsagePeriod.Today)} {TokenFormatter.Compact(row.Tokens)} token";
        if (row.Limit != null)
        {
            string summary = LimitFormatter.Summary(row.Limit, now);
            if (!string.IsNullOrWhiteSpace(summary))
                return $"{head}\n{summary}";
        }
        return head;
    }

    // ---------- Arama ve sonuç listesi ----------

    void ResetQueryState(bool updateHeight)
    {
        _searchTimer.Stop();
        _suppressTextChanged = true;
        try
        {
            if (SearchBox.Text.Length > 0)
                SearchBox.Text = "";
        }
        finally
        {
            _suppressTextChanged = false;
        }

        SearchPlaceholder.Visibility = Visibility.Visible;
        ClearQueryButton.Visibility = Visibility.Collapsed;

        _inSearchMode = false;
        _selectedIndex = -1;
        _results.Clear();
        _resultVisuals.Clear();
        ResultsListPanel.Children.Clear();
        EmptyResultsState.Visibility = Visibility.Collapsed;

        UpdateWidgetsAreaVisibility();
        if (updateHeight) UpdateTargetHeight();
    }

    void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressTextChanged) return;

        bool hasText = SearchBox.Text.Length > 0;
        SearchPlaceholder.Visibility = hasText ? Visibility.Collapsed : Visibility.Visible;
        ClearQueryButton.Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;

        string query = SearchBox.Text.Trim();
        if (string.IsNullOrEmpty(query))
        {
            _searchTimer.Stop();
            _inSearchMode = false;
            _selectedIndex = -1;
            _results.Clear();
            _resultVisuals.Clear();
            ResultsListPanel.Children.Clear();
            EmptyResultsState.Visibility = Visibility.Collapsed;

            RefreshLiveWidgets(updateHeight: false);
            UpdateWidgetsAreaVisibility();
            UpdateTargetHeight();
            return;
        }

        _searchTimer.Stop();
        _searchTimer.Start();
    }

    void ExecuteSearch(string query)
    {
        if (string.IsNullOrEmpty(query))
        {
            _inSearchMode = false;
            _selectedIndex = -1;
            UpdateWidgetsAreaVisibility();
            UpdateTargetHeight();
            return;
        }

        IReadOnlyList<LauncherItem> found;
        try { found = _backend.Search(query, MaxResults) ?? Array.Empty<LauncherItem>(); }
        catch { found = Array.Empty<LauncherItem>(); }

        ShowResults(found, keepSelection: false);
        SearchMore(query, found);
    }

    /// <summary>Dosyalar ve döviz sonucu biraz sonra gelir; sorgu bu arada değiştiyse yok sayılır.</summary>
    async void SearchMore(string query, IReadOnlyList<LauncherItem> found)
    {
        IReadOnlyList<LauncherItem> late;
        try { late = await _backend.SearchMoreAsync(query, MaxResults); }
        catch (Exception e) { System.Diagnostics.Debug.WriteLine(e); return; }
        if (late.Count == 0 || !IsVisible || !_inSearchMode || SearchBox.Text.Trim() != query) return;
        ShowResults(LauncherSearch.Combine(found.Where(i => !_backend.StaysOpen(i)).ToArray() /* bekleme satırı */, late, MaxResults), keepSelection: true);
    }

    void ShowResults(IReadOnlyList<LauncherItem> found, bool keepSelection)
    {
        // İlk satırdaki seçim yeni ilk satıra geçer; kullanıcı başka satıra indiyse orada kalır.
        var selected = keepSelection && _selectedIndex > 0 ? _results[_selectedIndex] : null;
        _inSearchMode = true;
        _results.Clear();
        _resultVisuals.Clear();
        ResultsListPanel.Children.Clear();

        int count = Math.Min(found.Count, MaxResults);
        for (int i = 0; i < count; i++)
            _results.Add(found[i]);

        if (_results.Count == 0)
        {
            _selectedIndex = -1;
            ResultsListPanel.Visibility = Visibility.Collapsed;
            EmptyResultsState.Visibility = Visibility.Visible;
        }
        else
        {
            EmptyResultsState.Visibility = Visibility.Collapsed;
            ResultsListPanel.Visibility = Visibility.Visible;
            for (int i = 0; i < _results.Count; i++)
            {
                var row = BuildResultRow(_results[i], i);
                _resultVisuals.Add(row);
                ResultsListPanel.Children.Add(row.Root);
            }
            _selectedIndex = selected == null ? 0 : Math.Max(0, _results.IndexOf(selected));
            UpdateResultSelectionVisuals();
        }

        UpdateWidgetsAreaVisibility();
        UpdateTargetHeight();
    }

    ResultRowVisual BuildResultRow(LauncherItem item, int index)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // Sol kenar seçim vurgu çubuğu
        var accentBar = new Border
        {
            Width = 3,
            Height = 20,
            CornerRadius = new CornerRadius(1.5),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(-8, 0, 0, 0),
            Visibility = Visibility.Collapsed,
        };

        // Simge yuvası (32 x 32)
        ImageSource? icon = SafeIcon(item);
        FrameworkElement iconVisual;
        TextBlock? fallbackGlyph = null;
        if (icon != null)
        {
            var img = new Image
            {
                Source = icon,
                Width = 22,
                Height = 22,
                Stretch = Stretch.Uniform,
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            iconVisual = img;
        }
        else
        {
            fallbackGlyph = new TextBlock
            {
                FontFamily = _iconFont ?? FontFamily,
                Text = _backend.Glyph(item),
                FontSize = 15,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            iconVisual = fallbackGlyph;
        }

        var iconWell = new Border
        {
            Width = 32,
            Height = 32,
            CornerRadius = new CornerRadius(9),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Child = iconVisual,
        };

        var leftSlot = new Grid();
        leftSlot.Children.Add(accentBar);
        leftSlot.Children.Add(iconWell);
        Grid.SetColumn(leftSlot, 0);
        grid.Children.Add(leftSlot);

        // Ad ve isteğe bağlı detay
        var textStack = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 10, 0),
        };
        var nameText = new TextBlock
        {
            Text = item.Name,
            FontSize = item.Kind == LauncherItemKind.Answer ? 17 : 13.5,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        textStack.Children.Add(nameText);

        TextBlock? detailText = null;
        if (!string.IsNullOrWhiteSpace(item.Detail))
        {
            detailText = new TextBlock
            {
                Text = item.Detail,
                FontSize = 11,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 1, 0, 0),
            };
            textStack.Children.Add(detailText);
        }
        Grid.SetColumn(textStack, 1);
        grid.Children.Add(textStack);

        // Tür etiketi: UYGULAMA / PENCERE / DOSYA…
        var kindText = new TextBlock
        {
            Text = item.Kind switch
            {
                LauncherItemKind.Window => "PENCERE",
                LauncherItemKind.File => "DOSYA",
                LauncherItemKind.Workspace => "DÜZEN",
                LauncherItemKind.Command => "KOMUT",
                LauncherItemKind.Answer => "ENTER İLE KOPYALA",
                _ => "UYGULAMA",
            },
            FontSize = 9.5,
            FontWeight = FontWeights.SemiBold,
        };
        var kindChip = new Border
        {
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(7, 2.5, 7, 2.5),
            VerticalAlignment = VerticalAlignment.Center,
            Child = kindText,
        };
        Grid.SetColumn(kindChip, 2);
        grid.Children.Add(kindChip);

        var root = new Border
        {
            Height = 44,
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 0, 10, 0),
            Margin = new Thickness(0, 1, 0, 1),
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            Cursor = Cursors.Hand,
            Child = grid,
        };

        int capturedIndex = index;
        var capturedItem = item;
        root.MouseEnter += (_, _) =>
        {
            if (_selectedIndex == capturedIndex) return;
            _selectedIndex = capturedIndex;
            UpdateResultSelectionVisuals();
        };
        root.MouseLeftButtonUp += (_, args) =>
        {
            args.Handled = true;
            ActivateItem(capturedItem);
        };
        AttachJumpMenu(root, item, null);

        return new ResultRowVisual(item, root, accentBar, iconWell, fallbackGlyph, nameText, detailText, kindChip, kindText);
    }

    /// <summary>
    /// Sağ tık menüsü: uygulamanın kendi atlama listesi (ör. Chrome → Yeni Gizli pencere, son kapatılanlar),
    /// ardından varsa GlassIsland'ın kendi işlemi. Liste her açılışta okunur, boşsa menü açılmaz.
    /// </summary>
    void AttachJumpMenu(FrameworkElement target, LauncherItem item, MenuItem? extra)
    {
        var menu = JumpMenu.Create();
        target.ContextMenu = menu;
        if (item.Kind == LauncherItemKind.File)
        {
            AddFileAction("Klasörde göster", () => Services.DownloadService.Reveal(item.Id));
            if (_settings.UsesShelf()) AddFileAction("Rafa at", () => _island.Shelf.Add([item.Id]));
            AddFileAction("Yolu kopyala", () => Clipboard.SetDataObject(item.Id, true));
            return;

            void AddFileAction(string text, Action run)
            {
                var entry = new MenuItem { Header = text };
                entry.Click += (_, _) => { HideLauncher(); run(); };
                menu.Items.Add(entry);
            }
        }
        target.ContextMenuOpening += (_, e) =>
        {
            if (!JumpMenu.Fill(menu, item.Kind == LauncherItemKind.App ? item.Id : null, HideLauncher, extra)) e.Handled = true;
        };
    }

    void UpdateResultSelectionVisuals()
    {
        bool light = _settings.LightGlass;
        var selectedFill = light ? LightRowSelectedFill : DarkRowSelectedFill;
        var selectedBorder = light ? LightRowSelectedBorder : DarkRowSelectedBorder;
        var accent = light ? LightAccentBrush : DarkAccentBrush;
        var primaryFg = light ? LightForeground : DarkForeground;
        var mutedFg = light ? LightMutedForeground : DarkMutedForeground;
        var iconWellFill = light ? LightIconWellFill : DarkIconWellFill;
        var appChipFill = light ? LightChipFill : DarkChipFill;
        var winChipFill = light ? LightWindowChipFill : DarkWindowChipFill;
        var winChipFg = light ? LightWindowChipFg : DarkWindowChipFg;

        for (int i = 0; i < _resultVisuals.Count; i++)
        {
            var row = _resultVisuals[i];
            bool selected = i == _selectedIndex;

            row.Root.Background = selected ? selectedFill : Brushes.Transparent;
            row.Root.BorderBrush = selected ? selectedBorder : Brushes.Transparent;
            row.AccentBar.Background = accent;
            row.AccentBar.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
            row.IconWell.Background = iconWellFill;

            if (row.FallbackGlyph != null)
                row.FallbackGlyph.Foreground = selected ? primaryFg : mutedFg;

            row.NameText.Foreground = primaryFg;
            if (row.DetailText != null)
                row.DetailText.Foreground = mutedFg;

            if (row.Item.Kind == LauncherItemKind.Window)
            {
                row.KindChip.Background = winChipFill;
                row.KindText.Foreground = winChipFg;
            }
            else
            {
                row.KindChip.Background = appChipFill;
                row.KindText.Foreground = mutedFg;
            }
        }
    }

    ImageSource? SafeIcon(LauncherItem item)
    {
        try { return _backend.Icon(item); }
        catch { return null; }
    }

    void ActivateItem(LauncherItem item)
    {
        bool stay = _backend.StaysOpen(item);
        if (!stay) HideLauncher();
        try
        {
            _backend.Activate(item);
        }
        catch
        {
            // Arka uç hatası uygulamayı çökertmesin.
        }
        if (!stay) return;
        RefreshWorkspaces();
        ResetQueryState(updateHeight: true);
        FocusSearchBox();
    }

    // ---------- Klavye ve düğme olayları ----------

    void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                if (!string.IsNullOrEmpty(SearchBox.Text))
                {
                    SearchBox.Text = "";
                    FocusSearchBox();
                }
                else
                {
                    HideLauncher();
                }
                e.Handled = true;
                break;

            case Key.Down:
                FlushPendingSearch();
                if (_results.Count > 0)
                {
                    _selectedIndex = (_selectedIndex + 1) % _results.Count;
                    UpdateResultSelectionVisuals();
                    e.Handled = true;
                }
                break;

            case Key.Up:
                FlushPendingSearch();
                if (_results.Count > 0)
                {
                    _selectedIndex = (_selectedIndex - 1 + _results.Count) % _results.Count;
                    UpdateResultSelectionVisuals();
                    e.Handled = true;
                }
                break;

            case Key.Enter:
                FlushPendingSearch();
                if (_results.Count > 0 && _selectedIndex >= 0 && _selectedIndex < _results.Count)
                {
                    ActivateItem(_results[_selectedIndex]);
                    e.Handled = true;
                }
                break;
        }
    }

    void FlushPendingSearch()
    {
        if (!_searchTimer.IsEnabled) return;
        _searchTimer.Stop();
        ExecuteSearch(SearchBox.Text.Trim());
    }

    void SearchBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        FocusSearchBox();
    }

    void SearchBox_FocusChanged(object sender, KeyboardFocusChangedEventArgs e)
    {
        UpdateSearchBorderFocusVisual();
    }

    void ClearQueryButton_Click(object sender, RoutedEventArgs e)
    {
        SearchBox.Text = "";
        FocusSearchBox();
    }

    void MediaPrevious_Click(object sender, RoutedEventArgs e)
    {
        _island.RequestPrevious();
        ScheduleMediaSync();
    }

    void MediaPlayPause_Click(object sender, RoutedEventArgs e)
    {
        _island.RequestPlayPause();
        ScheduleMediaSync();
    }

    void MediaNext_Click(object sender, RoutedEventArgs e)
    {
        _island.RequestNext();
        ScheduleMediaSync();
    }

    void ScheduleMediaSync()
    {
        _mediaSyncTimer.Stop();
        _mediaSyncTimer.Start();
    }

    // ---------- Yükseklik animasyonu, yuvarlak köşe geometrisi ve pencere bölgesi ----------

    double ComputeTargetHeight()
    {
        ContentStack.UpdateLayout(); // yalnızca satırlar değiştiyse Measure eski boyu verir
        ContentStack.Measure(new Size(PanelWidth, double.PositiveInfinity));
        double desired = Math.Ceiling(ContentStack.DesiredSize.Height);
        return Math.Clamp(desired, MinPanelHeight, _maxPanelHeight);
    }

    void UpdateTargetHeight()
    {
        SetTargetHeight(ComputeTargetHeight());
    }

    void SetTargetHeight(double targetH)
    {
        _targetH = Math.Clamp(targetH, MinPanelHeight, _maxPanelHeight);
        if (Math.Abs(_targetH - _curH) < 0.35)
        {
            _curH = _targetH;
            ApplyHeight();
            StopAnimation();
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
        var now = ((RenderingEventArgs)e).RenderingTime;
        double dt = _lastFrame == TimeSpan.Zero ? 1.0 / 60 : Math.Clamp((now - _lastFrame).TotalSeconds, 0, 0.1);
        if (now == _lastFrame) return;
        _lastFrame = now;

        // Adayla aynı kare hızından bağımsız kritik sönümlü yay yumuşatması.
        double k = 1 - Math.Pow(1 - 0.24, dt * 60);
        _curH += (_targetH - _curH) * k;

        bool done = Math.Abs(_targetH - _curH) < 0.35;
        if (done) _curH = _targetH;

        ApplyHeight();
        if (done) StopAnimation();
    }

    void ApplyHeight(bool forceRegion = false)
    {
        var geo = BuildRoundedRectGeometry(PanelWidth, _curH, PanelRadius);
        _currentGeometry = geo;

        ShapeFill.Data = geo;
        ShapeSheen.Data = geo;
        ShapeRim.Data = geo;
        // 2 px çizgiyi şekle kırpmak tam 1 px iç kenar ışığı verir (pencere bölgesi tarafından kesilmez).
        ShapeRim.Clip = geo;

        PanelContainer.Height = _curH;
        UpdateRegion(force: forceRegion);
    }

    void UpdateRegion(bool force = false)
    {
        if (_hwnd == IntPtr.Zero || _currentGeometry == null) return;
        var target = PresentationSource.FromVisual(this)?.CompositionTarget;
        double scaleX = target?.TransformToDevice.M11 ?? 1.0;
        double scaleY = target?.TransformToDevice.M22 ?? 1.0;

        var key = (Math.Round(_curH, 1), scaleX, scaleY);
        if (!force && _lastRegionKey == key) return;
        _lastRegionKey = key;

        Glass.SetGeometryRegion(_hwnd, _currentGeometry, scaleX, scaleY);
    }

    static PathGeometry BuildRoundedRectGeometry(double width, double height, double radius)
    {
        double w = Math.Max(2.0, width);
        double h = Math.Max(2.0, height);
        double r = Math.Min(radius, Math.Min(w, h) / 2.0);

        var fig = new PathFigure(new Point(r, 0), new PathSegment[]
        {
            new LineSegment(new Point(w - r, 0), isStroked: true),
            new ArcSegment(new Point(w, r), new Size(r, r), 0, false, SweepDirection.Clockwise, isStroked: true),
            new LineSegment(new Point(w, h - r), isStroked: true),
            new ArcSegment(new Point(w - r, h), new Size(r, r), 0, false, SweepDirection.Clockwise, isStroked: true),
            new LineSegment(new Point(r, h), isStroked: true),
            new ArcSegment(new Point(0, h - r), new Size(r, r), 0, false, SweepDirection.Clockwise, isStroked: true),
            new LineSegment(new Point(0, r), isStroked: true),
            new ArcSegment(new Point(r, 0), new Size(r, r), 0, false, SweepDirection.Clockwise, isStroked: true),
        }, closed: true) { IsFilled = true };

        var geo = new PathGeometry(new[] { fig });
        geo.Freeze();
        return geo;
    }

    static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
