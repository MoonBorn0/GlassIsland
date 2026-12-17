using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GlassIsland.App.Native;
using GlassIsland.Core;

namespace GlassIsland.App;

/// <summary>
/// Sağ ekran kenarına yapışık cam token çubuğu. Veriyi adayla aynı durum makinesinden okur.
/// </summary>
public partial class SidebarWindow : Window
{
    const int MaxRings = 4;
    const double SystemBarWidth = 36.0;
    const double RingItemHeight = 62.0;
    const double MinExpandedHeight = 148.0;

    static readonly SolidColorBrush DarkAcrylicFill = Frozen(Color.FromArgb(0xD8, 0x0E, 0x0F, 0x14));
    static readonly SolidColorBrush DarkOpaqueFill = Frozen(Color.FromArgb(0xFF, 0x0E, 0x0F, 0x14));
    static readonly SolidColorBrush LightAcrylicFill = Frozen(Color.FromArgb(0xD0, 0xF4, 0xF6, 0xFA));
    static readonly SolidColorBrush LightOpaqueFill = Frozen(Color.FromArgb(0xF2, 0xF4, 0xF6, 0xFA));

    static readonly SolidColorBrush DarkForeground = Frozen(Color.FromRgb(0xF5, 0xF7, 0xFF));
    static readonly SolidColorBrush LightForeground = Frozen(Color.FromRgb(0x14, 0x16, 0x1C));
    static readonly SolidColorBrush DarkMutedForeground = Frozen(Color.FromArgb(0x9E, 0xF5, 0xF7, 0xFF));
    static readonly SolidColorBrush LightMutedForeground = Frozen(Color.FromArgb(0x8C, 0x14, 0x16, 0x1C));

    static readonly SolidColorBrush DangerBrush = Frozen(Color.FromRgb(0xFF, 0x7A, 0x7A));
    static readonly SolidColorBrush PinActiveDarkBrush = Frozen(Color.FromRgb(0x8F, 0xB8, 0xFF));
    static readonly SolidColorBrush PinActiveLightBrush = Frozen(Color.FromRgb(0x2B, 0x64, 0xC8));

    static readonly SolidColorBrush BarTrackDarkBrush = Frozen(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush BarTrackLightBrush = Frozen(Color.FromArgb(0x26, 0x14, 0x16, 0x1C));
    static readonly SolidColorBrush BarFillDarkBrush = Frozen(Color.FromRgb(0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush BarFillLightBrush = Frozen(Color.FromArgb(0xD9, 0x14, 0x16, 0x1C));
    static readonly SolidColorBrush DividerDarkBrush = Frozen(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush DividerLightBrush = Frozen(Color.FromArgb(0x22, 0x14, 0x16, 0x1C));
    static readonly SolidColorBrush RingHoverDarkBrush = Frozen(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush RingHoverLightBrush = Frozen(Color.FromArgb(0x16, 0x14, 0x16, 0x1C));

    static readonly PathGeometry EmptyGeometry = FrozenEmptyGeometry();

    enum LeftPanelMode { None, HoverCard, Settings }

    sealed record RingVisual(string Source, Border Root, LimitRing Ring, TextBlock Label);

    readonly IslandStateMachine _machine;
    AppSettings _settings;
    IntPtr _hwnd;

    readonly Brush? _darkRimBrush;
    readonly Brush? _lightRimBrush;
    readonly List<RingVisual> _ringVisuals = new();

    readonly DispatcherTimer _pollTimer;
    readonly DispatcherTimer _collapseTimer;
    readonly DispatcherTimer _cardCloseTimer;
    readonly DispatcherTimer _settingsLeaveTimer;

    bool _suppressed;
    bool _expanded;
    bool _settingsOpen;
    bool _hoverZoneActive;
    bool _animating;
    string? _hoveredSource;
    LeftPanelMode _displayedPanelMode;

    double _curStripW, _curStripH, _targetStripW, _targetStripH;
    double _curPanelOpen, _targetPanelOpen;
    double _curPanelW, _targetPanelW;
    double _curPanelH, _targetPanelH;
    double _curPanelRadius, _targetPanelRadius;
    double _curPanelY, _targetPanelY;
    TimeSpan _lastFrame;

    CostTable _lastTable = new(Array.Empty<CostRow>(), 0, null);
    bool _hasSystemStats;
    string? _systemSignature;
    string? _cardSignature;

    PathGeometry? _currentGeometry;
    SidebarGeometryLayout _lastLayout;
    (bool Suppressed, double SW, double SH, double PO, double PW, double PH, double PY, bool HoverZone, double ScaleX, double ScaleY)? _lastRegionKey;

    /// <summary>Kullanıcı çubuktaki ayarları değiştirdi; App kaydeder, adaya ve tepsiye de uygular.</summary>
    public event Action<AppSettings>? SettingsChanged;

    public SidebarWindow(IslandStateMachine machine, AppSettings settings)
    {
        _machine = machine;
        _settings = settings;
        InitializeComponent();

        _darkRimBrush = ShapeRim.Stroke;
        _lightRimBrush = TryFindResource("GlassRimBrushLight") as Brush ?? _darkRimBrush;

        _expanded = settings.SidebarPinned;
        _curStripW = _targetStripW = _expanded ? SidebarGeometry.ExpandedWidth : SidebarGeometry.CollapsedWidth;
        _curStripH = _targetStripH = _expanded ? MinExpandedHeight : SidebarGeometry.CollapsedHeight;
        _curPanelW = _targetPanelW = SidebarGeometry.HoverCardWidth;
        _curPanelH = _targetPanelH = SidebarGeometry.HoverCardHeight;
        _curPanelRadius = _targetPanelRadius = SidebarGeometry.HoverCardRadius;
        _curPanelY = _targetPanelY = Height / 2.0;

        CollapsedHoverZone.Width = SidebarGeometry.CollapsedHoverWidth;
        CollapsedHoverZone.Height = SidebarGeometry.CollapsedHoverHeight;
        Canvas.SetLeft(CollapsedHoverZone, Width - SidebarGeometry.CollapsedHoverWidth);
        Canvas.SetTop(CollapsedHoverZone, (Height - SidebarGeometry.CollapsedHoverHeight) / 2.0);
        _hoverZoneActive = !_expanded;
        CollapsedHoverZone.Visibility = _hoverZoneActive ? Visibility.Visible : Visibility.Collapsed;

        SettingsView.RingDisplaySelected += mode => UpdateSetting(s => s.RingDisplay = mode);
        SettingsView.PeriodSelected += period => UpdateSetting(s => s.Period = period);
        SettingsView.SidebarPinnedToggled += pinned => UpdateSetting(s => s.SidebarPinned = pinned);
        SettingsView.AcrylicToggled += on => UpdateSetting(s => s.Acrylic = on);
        SettingsView.LightGlassToggled += on => UpdateSetting(s => s.LightGlass = on);
        SettingsView.CloseRequested += CloseSettings;

        SourceInitialized += OnSourceInitialized;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

        _pollTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => OnPollTick(), Dispatcher);

        _collapseTimer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher) { Interval = TimeSpan.FromMilliseconds(700) };
        _collapseTimer.Tick += (_, _) =>
        {
            _collapseTimer.Stop();
            if (_suppressed || _settings.SidebarPinned || _settingsOpen || IsPointerOverSidebarOrPanel()) return;
            _expanded = false;
            ClearHoverCardState();
            UpdateLayoutTargets();
        };

        _cardCloseTimer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher) { Interval = TimeSpan.FromMilliseconds(180) };
        _cardCloseTimer.Tick += (_, _) =>
        {
            _cardCloseTimer.Stop();
            if (_settingsOpen) return;
            if (IsPointerOverAnyRing() || LeftPanelHost.IsMouseOver || PanelNeckHitZone.IsMouseOver) return;
            if (_hoveredSource == null) return;
            _hoveredSource = null;
            UpdateRingHoverStyles();
            UpdateLayoutTargets();
        };

        _settingsLeaveTimer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher) { Interval = TimeSpan.FromSeconds(1.5) };
        _settingsLeaveTimer.Tick += (_, _) =>
        {
            _settingsLeaveTimer.Stop();
            if (!_settingsOpen || IsPointerOverSidebarOrPanel()) return;
            _settingsOpen = false;
            if (!_settings.SidebarPinned)
                _expanded = false;
            ClearHoverCardState();
            UpdateLayoutTargets();
        };
    }

    protected override void OnClosed(EventArgs e)
    {
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _pollTimer.Stop();
        _collapseTimer.Stop();
        _cardCloseTimer.Stop();
        _settingsLeaveTimer.Stop();
        if (_animating)
        {
            CompositionTarget.Rendering -= OnRendering;
            _animating = false;
        }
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
        if (HwndSource.FromHwnd(_hwnd) is { } src) src.CompositionTarget.BackgroundColor = Colors.Transparent;
        Glass.PrepareWindow(_hwnd);
        PositionWindow();
        ApplySettings(_settings);
        PollData();
        SnapInitialDimensions();
        ApplySize();
        _pollTimer.Start();
    }

    void PositionWindow()
    {
        var work = SystemParameters.WorkArea;
        Left = work.Right - Width;
        Top = work.Top + (work.Height - Height) / 2.0;
        UpdateRegion(force: true);
    }

    void SnapInitialDimensions()
    {
        _expanded = _settings.SidebarPinned;
        _curStripW = _targetStripW = _expanded ? SidebarGeometry.ExpandedWidth : SidebarGeometry.CollapsedWidth;
        _curStripH = _targetStripH = _expanded ? ComputeExpandedStripHeight() : SidebarGeometry.CollapsedHeight;
    }

    // ---------- Dış API (sabit imzalar) ----------

    public void ApplySettings(AppSettings settings)
    {
        _settings = settings;
        bool light = settings.LightGlass;

        Foreground = light ? LightForeground : DarkForeground;
        ShapeFill.Fill = settings.Acrylic
            ? (light ? LightAcrylicFill : DarkAcrylicFill)
            : (light ? LightOpaqueFill : DarkOpaqueFill);
        ShapeRim.Stroke = light ? _lightRimBrush : _darkRimBrush;

        var dividerBrush = light ? DividerLightBrush : DividerDarkBrush;
        SystemDivider.Background = dividerBrush;
        ControlsDivider.Background = dividerBrush;

        UpdatePinButtonVisual();
        SettingsView.Sync(settings);

        _systemSignature = null;
        _cardSignature = null;

        if (!_suppressed)
        {
            if (settings.SidebarPinned)
            {
                _collapseTimer.Stop();
                _expanded = true;
            }
            else if (!_settingsOpen && !IsPointerOverSidebarOrPanel())
            {
                _expanded = false;
                ClearHoverCardState();
            }
        }

        UpdateRingHoverStyles();
        if (_hwnd != IntPtr.Zero && !_suppressed)
        {
            PollData();
            UpdateLayoutTargets();
        }
    }

    /// <summary>Tam ekran uygulama ön plandayken true: çubuk tamamen gizlenir (iğneli olsa bile).</summary>
    public void SetSuppressed(bool suppressed)
    {
        if (suppressed == _suppressed) return;
        _suppressed = suppressed;

        if (_suppressed)
        {
            _collapseTimer.Stop();
            _cardCloseTimer.Stop();
            _settingsLeaveTimer.Stop();
            if (_animating)
            {
                CompositionTarget.Rendering -= OnRendering;
                _animating = false;
            }
            _settingsOpen = false;
            ClearHoverCardState();
            _curPanelOpen = _targetPanelOpen = 0;
            _displayedPanelMode = LeftPanelMode.None;
            LeftPanelHost.Visibility = Visibility.Collapsed;
            PanelNeckHitZone.Visibility = Visibility.Collapsed;
            RootCanvas.Visibility = Visibility.Collapsed;
            UpdateRegion(force: true);
        }
        else
        {
            RootCanvas.Visibility = Visibility.Visible;
            _expanded = _settings.SidebarPinned;
            PollData();
            _curStripW = _targetStripW = _expanded ? SidebarGeometry.ExpandedWidth : SidebarGeometry.CollapsedWidth;
            _curStripH = _targetStripH = _expanded ? ComputeExpandedStripHeight() : SidebarGeometry.CollapsedHeight;
            UpdateLayoutTargets();
            ApplySize();
            UpdateRegion(force: true);
        }
    }

    void RaiseSettingsChanged(AppSettings s) => SettingsChanged?.Invoke(s);

    void UpdateSetting(Action<AppSettings> mutate)
    {
        mutate(_settings);
        ApplySettings(_settings);
        RaiseSettingsChanged(_settings);
    }

    void UpdatePinButtonVisual()
    {
        if (_settings.SidebarPinned)
        {
            PinButton.Content = "\uE77A";
            PinButton.ToolTip = "Sabitlemeyi kaldır";
            PinButton.Foreground = _settings.LightGlass ? PinActiveLightBrush : PinActiveDarkBrush;
        }
        else
        {
            PinButton.Content = "\uE718";
            PinButton.ToolTip = "Sabitle";
            PinButton.ClearValue(Control.ForegroundProperty);
        }
    }

    // ---------- Veri çekme (1 sn DispatcherTimer) ----------

    void OnPollTick()
    {
        if (_suppressed) return;

        PollData();

        if (_settingsOpen)
        {
            if (!_animating && !IsPointerOverSidebarOrPanel() && !_settingsLeaveTimer.IsEnabled)
                _settingsLeaveTimer.Start();
        }
        else if (_expanded && !_settings.SidebarPinned && !_animating && !IsPointerOverSidebarOrPanel() && !_collapseTimer.IsEnabled)
        {
            _collapseTimer.Start();
        }

        UpdateLayoutTargets();
    }

    void PollData()
    {
        var now = DateTime.UtcNow;
        var view = _machine.Current(now);
        var table = CostTable.Build(view.Limits, view.Usage, _settings.Period);
        _lastTable = table;

        ApplyRings(table);
        ApplySystemStats(view.System);

        if (_settingsOpen)
            SettingsView.UpdateCostTable(table, _settings.LightGlass);

        if (_hoveredSource != null && !_settingsOpen)
        {
            if (!UpdateHoverCardContent(_hoveredSource, table, now))
            {
                _hoveredSource = null;
                UpdateRingHoverStyles();
            }
        }
    }

    void ApplyRings(CostTable table)
    {
        int count = Math.Min(table.Rows.Count, MaxRings);
        if (count == 0)
        {
            if (_ringVisuals.Count > 0)
            {
                _ringVisuals.Clear();
                RingsPanel.Children.Clear();
            }
            RingsPanel.Visibility = Visibility.Collapsed;
            EmptyRingsText.Visibility = Visibility.Visible;
            return;
        }

        EmptyRingsText.Visibility = Visibility.Collapsed;
        RingsPanel.Visibility = Visibility.Visible;

        if (!RingSourcesMatch(table.Rows, count))
            RebuildRingVisuals(table.Rows, count);

        for (int i = 0; i < count; i++)
        {
            var row = table.Rows[i];
            var vis = _ringVisuals[i];
            vis.Ring.UpdateRemainingWithIcon(row.Source, row.RemainingPercent, _settings.LightGlass);
            vis.Label.Text = FormatRingLabel(row, _settings.RingDisplay);
        }
    }

    static string FormatRingLabel(CostRow row, RingDisplay display) => display switch
    {
        RingDisplay.Tokens => TokenFormatter.Compact(row.Tokens),
        RingDisplay.Cost => row.CostUsd is decimal cost ? UsageFormatter.Cost(cost) : "—",
        _ => row.RemainingPercent is double rem
            ? LimitFormatter.Percent(rem)
            : TokenFormatter.Compact(row.Tokens),
    };

    bool RingSourcesMatch(IReadOnlyList<CostRow> rows, int count)
    {
        if (_ringVisuals.Count != count) return false;
        for (int i = 0; i < count; i++)
            if (!string.Equals(_ringVisuals[i].Source, rows[i].Source, StringComparison.OrdinalIgnoreCase))
                return false;
        return true;
    }

    void RebuildRingVisuals(IReadOnlyList<CostRow> rows, int count)
    {
        _ringVisuals.Clear();
        RingsPanel.Children.Clear();

        for (int i = 0; i < count; i++)
        {
            string source = rows[i].Source;
            var ring = new LimitRing(36, 3)
            {
                HorizontalAlignment = HorizontalAlignment.Center,
            };

            var label = new TextBlock
            {
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis,
            };

            var stack = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            stack.Children.Add(ring);
            stack.Children.Add(label);

            var root = new Border
            {
                Width = 48,
                Height = 60,
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(0, 4, 0, 4),
                Margin = new Thickness(0, 1, 0, 1),
                Background = Brushes.Transparent,
                Child = stack,
            };

            string captured = source;
            root.MouseEnter += (_, _) => OnRingMouseEnter(captured);
            root.MouseLeave += (_, _) => OnRingMouseLeave();

            _ringVisuals.Add(new RingVisual(source, root, ring, label));
            RingsPanel.Children.Add(root);
        }

        UpdateRingHoverStyles();
    }

    void UpdateRingHoverStyles()
    {
        var hoverBrush = _settings.LightGlass ? RingHoverLightBrush : RingHoverDarkBrush;
        for (int i = 0; i < _ringVisuals.Count; i++)
        {
            var vis = _ringVisuals[i];
            bool active = !_settingsOpen && _hoveredSource != null
                && string.Equals(vis.Source, _hoveredSource, StringComparison.OrdinalIgnoreCase);
            vis.Root.Background = active ? hoverBrush : Brushes.Transparent;
        }
    }

    void ApplySystemStats(SystemStats? stats)
    {
        if (stats == null)
        {
            _hasSystemStats = false;
            SystemStatsPanel.Visibility = Visibility.Collapsed;
            _systemSignature = null;
            return;
        }

        _hasSystemStats = true;
        double cpu = Math.Clamp(stats.CpuPercent, 0, 100);
        double ram = Math.Clamp(stats.MemoryPercent, 0, 100);
        int cpuInt = (int)Math.Round(cpu);
        int ramInt = (int)Math.Round(ram);
        string usedGb = stats.MemoryUsedGb.ToString("0.#", CultureInfo.InvariantCulture);
        string totalGb = stats.MemoryTotalGb.ToString("0.#", CultureInfo.InvariantCulture);
        bool light = _settings.LightGlass;

        string sig = $"{(light ? 'L' : 'D')}|{cpuInt}|{ramInt}|{usedGb}|{totalGb}";
        if (sig == _systemSignature && SystemStatsPanel.Visibility == Visibility.Visible) return;
        _systemSignature = sig;

        SystemStatsPanel.Visibility = Visibility.Visible;
        var trackBrush = light ? BarTrackLightBrush : BarTrackDarkBrush;
        var normalFill = light ? BarFillLightBrush : BarFillDarkBrush;

        CpuTrackBg.Background = trackBrush;
        CpuBarFill.Background = cpu >= 85.0 ? DangerBrush : normalFill;
        CpuBarFill.Width = SystemBarWidth * (cpu / 100.0);
        CpuLabel.Text = $"CPU {cpuInt}";

        RamTrackBg.Background = trackBrush;
        RamBarFill.Background = ram >= 85.0 ? DangerBrush : normalFill;
        RamBarFill.Width = SystemBarWidth * (ram / 100.0);
        RamLabel.Text = $"RAM {ramInt}";
        RamBlock.ToolTip = $"{usedGb} / {totalGb} GB";
    }

    bool UpdateHoverCardContent(string source, CostTable table, DateTime now)
    {
        CostRow? row = null;
        int limit = Math.Min(table.Rows.Count, MaxRings);
        for (int i = 0; i < limit; i++)
        {
            if (string.Equals(table.Rows[i].Source, source, StringComparison.OrdinalIgnoreCase))
            {
                row = table.Rows[i];
                break;
            }
        }
        if (row == null) return false;

        string primaryText = row.RemainingPercent is double rem
            ? $"Kalan {LimitFormatter.Percent(rem)}"
            : "Limit yok";
        string tokensText = $"{UsageFormatter.PeriodName(_settings.Period)} {TokenFormatter.Compact(row.Tokens)} token";
        string? costText = row.CostUsd is decimal cost ? $"≈ {UsageFormatter.Cost(cost)}" : null;
        string? summaryText = row.Limit != null ? LimitFormatter.Summary(row.Limit, now) : null;
        bool isDanger = row.RemainingPercent is double r && r <= 10.0;

        string sig = $"{row.Source}|{_settings.LightGlass}|{primaryText}|{tokensText}|{costText}|{summaryText}|{(isDanger ? 1 : 0)}";
        if (sig == _cardSignature) return true;
        _cardSignature = sig;

        var sourceBrush = SourceIcons.BrushFor(row.Source);
        SourceIcons.ApplyTo(row.Source, CardHeaderIcon, CardHeaderFallback, sourceBrush, 14);
        CardHeaderName.Text = row.Source;

        CardPrimaryText.Text = primaryText;
        CardPrimaryText.Foreground = row.RemainingPercent.HasValue
            ? (isDanger ? DangerBrush : sourceBrush)
            : (_settings.LightGlass ? LightMutedForeground : DarkMutedForeground);

        if (!string.IsNullOrEmpty(costText))
        {
            CardCostText.Text = costText;
            CardCostText.Visibility = Visibility.Visible;
        }
        else
        {
            CardCostText.Text = "";
            CardCostText.Visibility = Visibility.Collapsed;
        }

        CardTokensText.Text = tokensText;

        if (!string.IsNullOrEmpty(summaryText))
        {
            CardLimitSummaryText.Text = summaryText;
            CardLimitSummaryText.Visibility = Visibility.Visible;
        }
        else
        {
            CardLimitSummaryText.Text = "";
            CardLimitSummaryText.Visibility = Visibility.Collapsed;
        }

        return true;
    }

    double ComputeExpandedStripHeight()
    {
        double ringsH = _ringVisuals.Count > 0 ? _ringVisuals.Count * RingItemHeight : 32.0;
        double statsH = _hasSystemStats ? 54.0 : 0.0;
        double controlsH = 66.0;
        double verticalPad = 24.0;
        double total = verticalPad + ringsH + statsH + controlsH;
        double maxH = Height - 2.0 * (SidebarGeometry.MaxFilletRadius + 8.0);
        return Math.Clamp(total, MinExpandedHeight, maxH);
    }

    double ComputeRingCenterY(string source)
    {
        for (int i = 0; i < _ringVisuals.Count; i++)
        {
            var vis = _ringVisuals[i];
            if (!string.Equals(vis.Source, source, StringComparison.OrdinalIgnoreCase)) continue;
            if (vis.Root.IsLoaded && vis.Root.ActualHeight > 0)
                return vis.Root.TranslatePoint(new Point(0, vis.Root.ActualHeight / 2.0), RootCanvas).Y;

            // İlk yerleşim tamamlanmadan önce tahmini halka merkezi
            double stripTop = (Height - ComputeExpandedStripHeight()) / 2.0;
            return stripTop + 12.0 + i * RingItemHeight + RingItemHeight / 2.0;
        }
        return Height / 2.0;
    }

    // ---------- Animasyon, geometri ve pencere bölgesi ----------

    void UpdateLayoutTargets()
    {
        if (_suppressed) return;

        bool shouldExpand = _expanded || _settings.SidebarPinned || _settingsOpen;
        double targetW = shouldExpand ? SidebarGeometry.ExpandedWidth : SidebarGeometry.CollapsedWidth;
        double targetH = shouldExpand ? ComputeExpandedStripHeight() : SidebarGeometry.CollapsedHeight;

        bool hoverZoneActive = !shouldExpand;
        CollapsedHoverZone.Visibility = hoverZoneActive ? Visibility.Visible : Visibility.Collapsed;
        if (hoverZoneActive != _hoverZoneActive)
        {
            _hoverZoneActive = hoverZoneActive;
            UpdateRegion();
        }

        LeftPanelMode desiredMode = LeftPanelMode.None;
        double pOpen = 0.0;
        double pW = _targetPanelW;
        double pH = _targetPanelH;
        double pR = _targetPanelRadius;
        double pY = _targetPanelY;

        if (_settingsOpen)
        {
            desiredMode = LeftPanelMode.Settings;
            pOpen = 1.0;
            pW = SidebarGeometry.SettingsPanelWidth;
            pH = SidebarGeometry.SettingsPanelHeight;
            pR = SidebarGeometry.SettingsPanelRadius;
            pY = Height / 2.0;
        }
        else if (shouldExpand && _hoveredSource != null)
        {
            if (UpdateHoverCardContent(_hoveredSource, _lastTable, DateTime.UtcNow))
            {
                desiredMode = LeftPanelMode.HoverCard;
                pOpen = 1.0;
                pW = SidebarGeometry.HoverCardWidth;
                pH = SidebarGeometry.HoverCardHeight;
                pR = SidebarGeometry.HoverCardRadius;
                pY = ComputeRingCenterY(_hoveredSource);
            }
            else
            {
                _hoveredSource = null;
                UpdateRingHoverStyles();
            }
        }

        if (desiredMode != LeftPanelMode.None && desiredMode != _displayedPanelMode)
        {
            _displayedPanelMode = desiredMode;
            HoverCardContent.Visibility = desiredMode == LeftPanelMode.HoverCard ? Visibility.Visible : Visibility.Collapsed;
            SettingsView.Visibility = desiredMode == LeftPanelMode.Settings ? Visibility.Visible : Visibility.Collapsed;
        }

        // Kapalıdan açılırken panel doğrudan hedef konumdan/boyuttan aksın; açıkken yumuşakça kayıp dönüşsün.
        if (pOpen > 0.5 && _curPanelOpen < 0.02)
        {
            _curPanelW = pW;
            _curPanelH = pH;
            _curPanelRadius = pR;
            _curPanelY = pY;
        }

        SetTarget(targetW, targetH, pOpen, pW, pH, pR, pY);
    }

    void SetTarget(double stripW, double stripH, double panelOpen, double panelW, double panelH, double panelRadius, double panelY)
    {
        if (Math.Abs(stripW - _targetStripW) < 0.1
            && Math.Abs(stripH - _targetStripH) < 0.1
            && Math.Abs(panelOpen - _targetPanelOpen) < 0.005
            && Math.Abs(panelW - _targetPanelW) < 0.5
            && Math.Abs(panelH - _targetPanelH) < 0.5
            && Math.Abs(panelRadius - _targetPanelRadius) < 0.5
            && Math.Abs(panelY - _targetPanelY) < 0.5)
        {
            return;
        }

        _targetStripW = stripW;
        _targetStripH = stripH;
        _targetPanelOpen = panelOpen;
        _targetPanelW = panelW;
        _targetPanelH = panelH;
        _targetPanelRadius = panelRadius;
        _targetPanelY = panelY;

        if (!_animating)
        {
            _animating = true;
            _lastFrame = TimeSpan.Zero;
            CompositionTarget.Rendering += OnRendering;
        }
    }

    void OnRendering(object? sender, EventArgs e)
    {
        if (_suppressed)
        {
            CompositionTarget.Rendering -= OnRendering;
            _animating = false;
            return;
        }

        var now = ((RenderingEventArgs)e).RenderingTime;
        double dt = _lastFrame == TimeSpan.Zero ? 1.0 / 60 : Math.Clamp((now - _lastFrame).TotalSeconds, 0, 0.1);
        if (now == _lastFrame) return;
        _lastFrame = now;

        // Ada ile aynı kare hızından bağımsız kritik sönümlü yay yumuşatması.
        double k = 1 - Math.Pow(1 - 0.22, dt * 60);
        _curStripW += (_targetStripW - _curStripW) * k;
        _curStripH += (_targetStripH - _curStripH) * k;
        _curPanelOpen += (_targetPanelOpen - _curPanelOpen) * k;
        _curPanelW += (_targetPanelW - _curPanelW) * k;
        _curPanelH += (_targetPanelH - _curPanelH) * k;
        _curPanelRadius += (_targetPanelRadius - _curPanelRadius) * k;
        _curPanelY += (_targetPanelY - _curPanelY) * k;

        bool done = Math.Abs(_targetStripW - _curStripW) < 0.35
                 && Math.Abs(_targetStripH - _curStripH) < 0.35
                 && Math.Abs(_targetPanelOpen - _curPanelOpen) < 0.008
                 && Math.Abs(_targetPanelW - _curPanelW) < 0.5
                 && Math.Abs(_targetPanelH - _curPanelH) < 0.5
                 && Math.Abs(_targetPanelRadius - _curPanelRadius) < 0.5
                 && Math.Abs(_targetPanelY - _curPanelY) < 0.5;

        if (done)
        {
            _curStripW = _targetStripW;
            _curStripH = _targetStripH;
            _curPanelOpen = _targetPanelOpen;
            _curPanelW = _targetPanelW;
            _curPanelH = _targetPanelH;
            _curPanelRadius = _targetPanelRadius;
            _curPanelY = _targetPanelY;
        }

        ApplySize();

        if (done)
        {
            CompositionTarget.Rendering -= OnRendering;
            _animating = false;

            if (_expanded && !_settings.SidebarPinned && !_settingsOpen && !IsPointerOverSidebarOrPanel() && !_collapseTimer.IsEnabled)
                _collapseTimer.Start();
            else if (_settingsOpen && !IsPointerOverSidebarOrPanel() && !_settingsLeaveTimer.IsEnabled)
                _settingsLeaveTimer.Start();
        }
    }

    void ApplySize()
    {
        var layout = SidebarGeometry.ComputeLayout(
            Width, Height,
            _curStripW, _curStripH,
            _curPanelOpen, _curPanelW, _curPanelH, _curPanelRadius, _curPanelY);
        var geo = SidebarGeometry.BuildGeometry(layout);
        _lastLayout = layout;
        _currentGeometry = geo;

        ShapeFill.Data = geo;
        ShapeSheen.Data = geo;
        ShapeRim.Data = geo;
        ShapeRim.Clip = geo;

        // Kapalı sekme hafifçe daha sade; açıldıkça tam cam derinliğine geçer.
        double expandT = Math.Clamp(
            (_curStripW - SidebarGeometry.CollapsedWidth) / (SidebarGeometry.ExpandedWidth - SidebarGeometry.CollapsedWidth),
            0.0, 1.0);
        double shapeOpacity = 0.78 + 0.22 * expandT;
        ShapeFill.Opacity = shapeOpacity;
        ShapeSheen.Opacity = shapeOpacity;
        ShapeRim.Opacity = shapeOpacity;

        Canvas.SetLeft(StripContainer, layout.StripX);
        Canvas.SetTop(StripContainer, layout.StripY);
        StripContainer.Width = layout.StripWidth;
        StripContainer.Height = layout.StripHeight;

        double bodyOpacity = Math.Clamp((_curStripW - 24.0) / 28.0, 0.0, 1.0);
        StripBody.Opacity = bodyOpacity;
        StripBody.IsHitTestVisible = _curStripW >= 40.0;

        if (layout.HasPanel)
        {
            Canvas.SetLeft(LeftPanelHost, layout.PanelX);
            Canvas.SetTop(LeftPanelHost, layout.PanelY);
            LeftPanelHost.Width = layout.PanelWidth;
            LeftPanelHost.Height = layout.PanelHeight;
            LeftPanelClip.Opacity = Math.Clamp((_curPanelOpen - 0.30) / 0.55, 0.0, 1.0);
            LeftPanelHost.IsHitTestVisible = _curPanelOpen >= 0.45;
            LeftPanelHost.Visibility = Visibility.Visible;

            if (layout.HasNeck)
            {
                double panelRight = layout.PanelX + layout.PanelWidth;
                double neckW = Math.Max(2.0, layout.StripX - panelRight + 4.0);
                double neckH = Math.Max(16.0, layout.NeckAttachHalf * 2.0 + 8.0);
                Canvas.SetLeft(PanelNeckHitZone, panelRight - 2.0);
                Canvas.SetTop(PanelNeckHitZone, layout.NeckY - neckH / 2.0);
                PanelNeckHitZone.Width = neckW;
                PanelNeckHitZone.Height = neckH;
                PanelNeckHitZone.Visibility = Visibility.Visible;
            }
            else
            {
                PanelNeckHitZone.Visibility = Visibility.Collapsed;
            }
        }
        else
        {
            LeftPanelHost.Visibility = Visibility.Collapsed;
            LeftPanelHost.IsHitTestVisible = false;
            PanelNeckHitZone.Visibility = Visibility.Collapsed;
            if (_targetPanelOpen < 0.01)
            {
                _displayedPanelMode = LeftPanelMode.None;
                HoverCardContent.Visibility = Visibility.Collapsed;
                SettingsView.Visibility = Visibility.Collapsed;
            }
        }

        UpdateRegion();
    }

    void UpdateRegion(bool force = false)
    {
        if (_hwnd == IntPtr.Zero) return;

        var target = PresentationSource.FromVisual(this)?.CompositionTarget;
        double scaleX = target?.TransformToDevice.M11 ?? 1.0;
        double scaleY = target?.TransformToDevice.M22 ?? 1.0;

        var key = (_suppressed, _curStripW, _curStripH, _curPanelOpen, _curPanelW, _curPanelH, _curPanelY, _hoverZoneActive, scaleX, scaleY);
        if (!force && _lastRegionKey == key) return;
        _lastRegionKey = key;

        if (_suppressed)
        {
            Glass.SetGeometryRegion(_hwnd, EmptyGeometry, scaleX, scaleY, new Rect(0, 0, 0, 0));
            return;
        }

        if (_currentGeometry == null) return;

        Rect? hoverRect = _hoverZoneActive
            ? new Rect(
                Width - SidebarGeometry.CollapsedHoverWidth,
                (Height - SidebarGeometry.CollapsedHoverHeight) / 2.0,
                SidebarGeometry.CollapsedHoverWidth,
                SidebarGeometry.CollapsedHoverHeight)
            : null;
        Glass.SetGeometryRegion(_hwnd, _currentGeometry, scaleX, scaleY, hoverRect);
    }

    // ---------- Fare ve düğme etkileşimleri ----------

    void ClearHoverCardState()
    {
        _cardCloseTimer.Stop();
        if (_hoveredSource != null)
        {
            _hoveredSource = null;
            UpdateRingHoverStyles();
        }
    }

    bool IsPointerOverAnyRing()
    {
        for (int i = 0; i < _ringVisuals.Count; i++)
            if (_ringVisuals[i].Root.IsMouseOver) return true;
        return false;
    }

    bool IsPointerOverSidebarOrPanel()
    {
        if (StripContainer.IsMouseOver || LeftPanelHost.IsMouseOver || PanelNeckHitZone.IsMouseOver)
            return true;
        if (_hoverZoneActive && CollapsedHoverZone.IsMouseOver)
            return true;

        if (!Glass.TryGetCursorPos(out int sx, out int sy)) return false;
        var src = PresentationSource.FromVisual(this)?.CompositionTarget;
        double scaleX = src?.TransformToDevice.M11 ?? 1.0;
        double scaleY = src?.TransformToDevice.M22 ?? 1.0;
        double wx = sx / scaleX - Left;
        double wy = sy / scaleY - Top;

        bool inStrip = wx >= _lastLayout.StripX - 4
                    && wx <= _lastLayout.StripX + _lastLayout.StripWidth + 2
                    && wy >= _lastLayout.StripY - _lastLayout.FilletRadius - 2
                    && wy <= _lastLayout.StripY + _lastLayout.StripHeight + _lastLayout.FilletRadius + 2;
        if (inStrip) return true;

        if (_lastLayout.HasPanel)
        {
            bool inPanel = wx >= _lastLayout.PanelX - 4
                        && wx <= _lastLayout.StripX + 2
                        && wy >= _lastLayout.PanelY - 4
                        && wy <= _lastLayout.PanelY + _lastLayout.PanelHeight + 4;
            if (inPanel) return true;
        }

        return false;
    }

    void CollapsedHoverZone_MouseEnter(object sender, MouseEventArgs e)
    {
        if (_suppressed) return;
        _collapseTimer.Stop();
        _expanded = true;
        PollData();
        UpdateLayoutTargets();
    }

    void Strip_MouseEnter(object sender, MouseEventArgs e)
    {
        if (_suppressed) return;
        _collapseTimer.Stop();
        _settingsLeaveTimer.Stop();
        if (!_expanded)
        {
            _expanded = true;
            PollData();
        }
        UpdateLayoutTargets();
    }

    void Strip_MouseLeave(object sender, MouseEventArgs e)
    {
        if (_suppressed) return;

        if (_settingsOpen)
        {
            _settingsLeaveTimer.Stop();
            _settingsLeaveTimer.Start();
            return;
        }

        if (_hoveredSource != null || _curPanelOpen > 0.02)
        {
            _cardCloseTimer.Stop();
            _cardCloseTimer.Start();
        }

        if (!_settings.SidebarPinned)
        {
            _collapseTimer.Stop();
            _collapseTimer.Start();
        }
    }

    void OnRingMouseEnter(string source)
    {
        if (_suppressed || _settingsOpen) return;
        _collapseTimer.Stop();
        _cardCloseTimer.Stop();
        _expanded = true;

        if (!string.Equals(_hoveredSource, source, StringComparison.OrdinalIgnoreCase))
        {
            _hoveredSource = source;
            _cardSignature = null;
            UpdateRingHoverStyles();
        }
        UpdateLayoutTargets();
    }

    void OnRingMouseLeave()
    {
        if (_suppressed || _settingsOpen) return;
        _cardCloseTimer.Stop();
        _cardCloseTimer.Start();
    }

    void PanelArea_MouseEnter(object sender, MouseEventArgs e)
    {
        if (_suppressed) return;
        _collapseTimer.Stop();
        _cardCloseTimer.Stop();
        _settingsLeaveTimer.Stop();
    }

    void PanelArea_MouseLeave(object sender, MouseEventArgs e)
    {
        if (_suppressed) return;

        if (_settingsOpen)
        {
            _settingsLeaveTimer.Stop();
            _settingsLeaveTimer.Start();
            return;
        }

        _cardCloseTimer.Stop();
        _cardCloseTimer.Start();
        if (!_settings.SidebarPinned)
        {
            _collapseTimer.Stop();
            _collapseTimer.Start();
        }
    }

    void PinButton_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressed) return;
        bool nextPinned = !_settings.SidebarPinned;
        UpdateSetting(s => s.SidebarPinned = nextPinned);
        // Sabitleme kaldırıldıysa fare hâlâ çubuk üstündeyken açık kalsın; çıkınca 700 ms sonra kapanır.
        if (!nextPinned)
        {
            _expanded = true;
            _collapseTimer.Stop();
            UpdateLayoutTargets();
        }
    }

    void GearButton_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressed) return;
        if (_settingsOpen)
        {
            CloseSettings();
            return;
        }

        _settingsOpen = true;
        _expanded = true;
        _collapseTimer.Stop();
        _settingsLeaveTimer.Stop();
        ClearHoverCardState();
        PollData();
        SettingsView.Sync(_settings);
        SettingsView.UpdateCostTable(_lastTable, _settings.LightGlass);
        UpdateLayoutTargets();
    }

    void CloseSettings()
    {
        if (!_settingsOpen) return;
        _settingsOpen = false;
        _settingsLeaveTimer.Stop();
        ClearHoverCardState();
        if (!_settings.SidebarPinned && !IsPointerOverSidebarOrPanel())
        {
            _collapseTimer.Stop();
            _collapseTimer.Start();
        }
        UpdateLayoutTargets();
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
}
