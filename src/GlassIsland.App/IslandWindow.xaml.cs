using System;
using System.Collections.Generic;
using System.Globalization;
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
using GlassIsland.Core;

namespace GlassIsland.App;

public partial class IslandWindow : Window
{
    const double TopMargin = 4;
    const double MaxRadius = 22;
    const double SystemBarWidth = 90;

    static readonly SolidColorBrush DoneBrush = Frozen(Color.FromRgb(0x6E, 0xE7, 0x9C));
    static readonly SolidColorBrush ErrorBrush = Frozen(Color.FromRgb(0xFF, 0x7A, 0x7A));
    static readonly SolidColorBrush WaitingBrush = Frozen(Color.FromRgb(0xFF, 0xB5, 0x47));
    static readonly SolidColorBrush FallbackHairlineDark = Frozen(Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush FallbackHairlineLight = Frozen(Color.FromArgb(0xE6, 0x1C, 0x1E, 0x24));
    static readonly SolidColorBrush BarTrackDarkBrush = Frozen(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush BarTrackLightBrush = Frozen(Color.FromArgb(0x26, 0x14, 0x16, 0x1C));
    static readonly SolidColorBrush BarFillDarkBrush = Frozen(Color.FromRgb(0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush BarFillLightBrush = Frozen(Color.FromArgb(0xD9, 0x14, 0x16, 0x1C));
    static readonly SolidColorBrush DividerDarkBrush = Frozen(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush DividerLightBrush = Frozen(Color.FromArgb(0x22, 0x14, 0x16, 0x1C));
    static readonly SolidColorBrush ColumnHoverDarkBrush = Frozen(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush ColumnHoverLightBrush = Frozen(Color.FromArgb(0x14, 0x14, 0x16, 0x1C));

    sealed record SourceColumnVisual(string Source, Border Root, LimitRing Ring, TextBlock MainText, TextBlock SubText);
    sealed record BubbleLimitVisual(string Source, LimitRing Ring);

    public IslandStateMachine Machine { get; } = new();

    public event Action? PlayPauseRequested;
    public event Action? NextRequested;
    public event Action? PreviousRequested;
    /// <summary>Kullanıcı adadaki yapay zeka durumuna tıkladı (ör. Claude penceresini öne getirmek için).</summary>
    public event Action<AiStatus>? AiActivated;
    /// <summary>Adadaki ayarlar panelinden bir ayar değişti (uygulama kaydeder ve tepsi menüsünü günceller).</summary>
    public event Action<AppSettings>? SettingsChanged;

    AppSettings _settings;
    IntPtr _hwnd;
    double _curW, _curH, _targetW, _targetH;
    double _curB, _targetB, _curBW, _targetBW;
    double _curCardH, _targetCardH, _curCardX, _targetCardX;
    bool _animating, _hovered, _hoveredFromZone, _hoverZoneActive, _hiddenForFullscreen, _mainWaiting, _bubbleWaiting, _settingsOpen;
    string? _hoveredSource;
    TimeSpan _lastFrame;
    IslandView _view = new(IslandViewKind.Idle);
    FrameworkElement? _shownPanel;
    readonly FrameworkElement[] _panels;
    PathGeometry? _currentGeometry;
    IslandGeometryLayout _lastLayout;
    (double W, double H, double B, double BW, double CardH, double CardX, bool HoverZone, double ScaleX, double ScaleY)? _lastRegionKey;
    string? _systemSignature;
    string? _cardSignature;
    readonly List<SourceColumnVisual> _sourceColumns = new();
    readonly List<BubbleLimitVisual> _bubbleLimitRings = new();
    readonly Brush? _normalRimBrush;
    readonly Brush _waitingRimDark;
    readonly Brush _waitingRimLight;
    readonly Brush _hairlineDark;
    readonly Brush _hairlineLight;
    readonly DispatcherTimer _tick;
    readonly DispatcherTimer _settingsLeaveTimer;
    readonly DispatcherTimer _cardCloseTimer;
    readonly DispatcherTimer _hoverLeaveTimer;
    int _tickCount;

    public IslandWindow(AppSettings settings)
    {
        _settings = settings;
        InitializeComponent();

        _panels = new FrameworkElement[]
        {
            IdleLimitsPanel, SettingsView, MediaCompact, MediaExpanded, AiPanel, LevelPanel, BatteryPanel
        };

        var (initW, initH) = IslandLayout.SizeFor(IslandViewKind.Idle, false);
        _curW = _targetW = initW;
        _curH = _targetH = initH;
        _curCardX = _targetCardX = Width / 2.0;
        _hoverZoneActive = true;

        IdleHoverZone.Width = IslandLayout.IdleHoverWidth;
        IdleHoverZone.Height = IslandLayout.IdleHoverHeight;
        Canvas.SetLeft(IdleHoverZone, (Width - IslandLayout.IdleHoverWidth) / 2.0);
        Canvas.SetTop(IdleHoverZone, 0);
        IdleHoverZone.Visibility = Visibility.Visible;

        _normalRimBrush = ShapeRim.Stroke;
        _waitingRimDark = TryFindResource("WaitingRimBrush") as Brush ?? WaitingBrush;
        _waitingRimLight = TryFindResource("WaitingRimBrushLight") as Brush ?? WaitingBrush;
        _hairlineDark = TryFindResource("HairlineDarkBrush") as Brush ?? FallbackHairlineDark;
        _hairlineLight = TryFindResource("HairlineLightBrush") as Brush ?? FallbackHairlineLight;

        SettingsView.RingDisplaySelected += mode => UpdateSetting(s => s.RingDisplay = mode);
        SettingsView.PeriodSelected += period => UpdateSetting(s => s.Period = period);
        SettingsView.AcrylicToggled += on => UpdateSetting(s => s.Acrylic = on);
        SettingsView.LightGlassToggled += on => UpdateSetting(s => s.LightGlass = on);
        SettingsView.CloseRequested += CloseSettings;

        SourceInitialized += OnSourceInitialized;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.BeginInvoke(PositionWindow);

        _tick = new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Background, (_, _) => OnTick(), Dispatcher);
        _settingsLeaveTimer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher) { Interval = TimeSpan.FromSeconds(1.5) };
        _settingsLeaveTimer.Tick += (_, _) => CloseSettings();

        _cardCloseTimer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher) { Interval = TimeSpan.FromMilliseconds(150) };
        _cardCloseTimer.Tick += (_, _) =>
        {
            _cardCloseTimer.Stop();
            if (IsPointerOverAnySourceColumn() || HoverCard.IsMouseOver || CardNeckHitZone.IsMouseOver) return;
            if (_hoveredSource == null) return;
            _hoveredSource = null;
            UpdateColumnHoverStyles();
            Refresh();
        };

        _hoverLeaveTimer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher) { Interval = TimeSpan.FromMilliseconds(140) };
        _hoverLeaveTimer.Tick += (_, _) =>
        {
            _hoverLeaveTimer.Stop();
            if (_settingsOpen || IsPointerOverIslandOrCard()) return;
            _hovered = false;
            _hoveredFromZone = false;
            ClearHoverCardState();
            Refresh();
        };
    }

    static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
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
        Left = (SystemParameters.PrimaryScreenWidth - Width) / 2;
        Top = 0;
        UpdateRegion(force: true);
    }

    public void ApplySettings(AppSettings settings)
    {
        _settings = settings;
        bool light = settings.LightGlass;
        Foreground = new SolidColorBrush(light ? Color.FromRgb(0x14, 0x16, 0x1C) : Color.FromRgb(0xF5, 0xF7, 0xFF));
        // Windows'un akrilik bulanıklığı pencere bölgesini yok sayıp tüm pencereyi kare boyuyor; bu yüzden kullanılmıyor.
        // Cam efekti açıksa yarı saydam dolgu (arkası soluk görünür), kapalıysa neredeyse opak.
        var fill = new SolidColorBrush(settings.Acrylic
            ? (light ? Color.FromArgb(0xD0, 0xF4, 0xF6, 0xFA) : Color.FromArgb(0xD8, 0x0E, 0x0F, 0x14))
            : (light ? Color.FromArgb(0xF2, 0xF4, 0xF6, 0xFA) : Color.FromArgb(0xF5, 0x0E, 0x0F, 0x14)));
        ShapeFill.Fill = fill;
        HairlineFill.Fill = light ? _hairlineLight : _hairlineDark;
        _systemSignature = null;
        _cardSignature = null;
        SettingsView.Sync(settings);
        UpdateColumnHoverStyles();
        ApplyRims();
        if (_hwnd != IntPtr.Zero) Refresh();
    }

    void UpdateSetting(Action<AppSettings> mutate)
    {
        mutate(_settings);
        ApplySettings(_settings);
        Refresh();
        SettingsChanged?.Invoke(_settings);
    }

    void ApplyRims()
    {
        var waitingRim = _settings.LightGlass ? _waitingRimLight : _waitingRimDark;
        ShapeRim.Stroke = (_mainWaiting || _bubbleWaiting) ? waitingRim : _normalRimBrush;
    }

    // ---------- Durum güncelleme ----------

    /// <summary>Servisler durum makinesini değiştirdikten sonra çağırır.</summary>
    public void Refresh()
    {
        var now = DateTime.UtcNow;
        var v = Machine.Current(now);
        bool kindChanged = v.Kind != _view.Kind;
        _view = v;

        if (_settingsOpen)
        {
            ApplySettingsMode();
            SetTarget(IslandLayout.SettingsWidth, IslandLayout.SettingsHeight, 0, 0, 0, _curCardX);
            return;
        }

        if (v.Kind != IslandViewKind.Idle || !_hovered)
            ClearHoverCardState();

        ApplyView(v, now, kindChanged);
        var (w, h) = IslandLayout.SizeFor(v.Kind, _hovered);
        double bw = !_hovered ? IslandLayout.BubbleWidthFor(v.Secondary) : 0;
        double b = bw > 0 ? IslandLayout.BubbleSize : 0;

        double cardH = 0;
        double cardX = _curCardX;
        if (v.Kind == IslandViewKind.Idle && _hovered && _hoveredSource != null)
        {
            if (UpdateHoverCardContent(_hoveredSource, v, now))
            {
                cardH = IslandLayout.CardHeight;
                cardX = ComputeColumnCenterX(_hoveredSource) ?? (_curCardX > 0 ? _curCardX : Width / 2.0);
            }
            else
            {
                _hoveredSource = null;
                UpdateColumnHoverStyles();
            }
        }

        SetTarget(w, h, b, bw, cardH, cardX);
    }

    void OnTick()
    {
        if (_settingsOpen)
        {
            if (!_animating && !Island.IsMouseOver && !_settingsLeaveTimer.IsEnabled)
                _settingsLeaveTimer.Start();
        }
        else if (_hovered && _hoveredFromZone && !_animating && !IsPointerOverIslandOrCard() && !IsCursorInExpandedTopBand())
        {
            // Üst kenardaki görünmez bölgeden açıldıysa ve fare adaya girmeden uzaklaştıysa kapat.
            _hovered = false;
            _hoveredFromZone = false;
            ClearHoverCardState();
        }
        // Süresi dolan ses/pil/yapay zeka görünümleri için yeniden değerlendir.
        Refresh();
        if (++_tickCount % 5 == 0) CheckFullscreen();
    }

    bool IsPointerOverIslandOrCard() =>
        Island.IsMouseOver || HoverCard.IsMouseOver || CardNeckHitZone.IsMouseOver;

    bool IsPointerOverAnySourceColumn()
    {
        for (int i = 0; i < _sourceColumns.Count; i++)
            if (_sourceColumns[i].Root.IsMouseOver) return true;
        return false;
    }

    bool IsCursorInExpandedTopBand()
    {
        if (!Glass.TryGetCursorPos(out int sx, out int sy)) return false;
        var src = PresentationSource.FromVisual(this)?.CompositionTarget;
        double scaleX = src?.TransformToDevice.M11 ?? 1.0;
        double scaleY = src?.TransformToDevice.M22 ?? 1.0;
        double wx = sx / scaleX - Left;
        double wy = sy / scaleY - Top;
        return wx >= _lastLayout.PillX - 4
            && wx <= _lastLayout.PillX + _lastLayout.PillWidth + 4
            && wy >= 0
            && wy <= TopMargin + _lastLayout.PillHeight + 4;
    }

    void CheckFullscreen()
    {
        bool fullscreen = Win32.SHQueryUserNotificationState(out var state) == 0 && state is 2 or 3 or 4;
        if (fullscreen == _hiddenForFullscreen) return;
        _hiddenForFullscreen = fullscreen;
        if (fullscreen) Hide(); else Show();
    }

    void ApplySettingsMode()
    {
        SetSpinner(false);
        SetAiPulse(false);
        SetEqualizer(false);
        SetBubbleSpinner(false);
        SetBubblePulse(false);
        Bubble.ToolTip = null;
        Bubble.Cursor = null;
        Island.Cursor = null;

        IdleHoverZone.Visibility = Visibility.Collapsed;
        if (_hoverZoneActive)
        {
            _hoverZoneActive = false;
            UpdateRegion();
        }

        if (_mainWaiting || _bubbleWaiting)
        {
            _mainWaiting = false;
            _bubbleWaiting = false;
            ApplyRims();
        }

        if (_shownPanel != SettingsView)
            ShowPanel(SettingsView);
    }

    void ApplyView(IslandView v, DateTime now, bool kindChanged)
    {
        FrameworkElement? panel = null;
        bool mainWaiting = false;
        switch (v.Kind)
        {
            case IslandViewKind.Idle:
                if (_hovered)
                {
                    ApplyIdlePanel(v, now);
                    panel = IdleLimitsPanel;
                }
                break;

            case IslandViewKind.Media:
                var m = v.Media!;
                MediaTitleSmall.Text = string.IsNullOrWhiteSpace(m.Title) ? "Bilinmeyen parça" : m.Title;
                MediaTitleLarge.Text = MediaTitleSmall.Text;
                MediaArtist.Text = m.Artist;
                PlayPauseButton.Content = m.IsPlaying ? "\uE769" : "\uE768";
                SetEqualizer(m.IsPlaying && !_hovered);
                panel = _hovered ? MediaExpanded : MediaCompact;
                break;

            case IslandViewKind.Ai:
                var ai = v.Ai!;
                bool running = ai.State == AiState.Running;
                bool waiting = ai.State == AiState.Waiting;
                mainWaiting = waiting;
                AiText.Text = !string.IsNullOrWhiteSpace(ai.Text) ? ai.Text : ai.State switch
                {
                    AiState.Running => $"{ai.Source} çalışıyor",
                    AiState.Waiting => $"{ai.Source} onay bekliyor",
                    AiState.Done => $"{ai.Source} bitti",
                    _ => $"{ai.Source}: hata",
                };
                AiTokens.Text = ai.Tokens is long t ? TokenFormatter.Format(t) + " token" : "";

                var aiLimit = v.Limits?.FirstOrDefault(l =>
                    l.Primary != null && string.Equals(l.Source, ai.Source, StringComparison.OrdinalIgnoreCase));
                if (aiLimit is { Primary: { } primary })
                {
                    string summary = LimitFormatter.Summary(aiLimit, now);
                    AiLimitRing.Update(aiLimit.Source, primary.UsedPercent, _settings.LightGlass, showIcon: false);
                    AiLimitRing.ToolTip = summary;
                    AiLimitRing.Margin = new Thickness(0, 0, string.IsNullOrEmpty(AiTokens.Text) ? 0 : 6, 0);
                    AiLimitRing.Visibility = Visibility.Visible;

                    // 80 px yüksekliğe sığması için "Son güncelleme" yerine limit özeti alt satırda gösterilir.
                    AiDetails.FontSize = 12;
                    AiDetails.TextWrapping = TextWrapping.NoWrap;
                    AiDetails.TextTrimming = TextTrimming.CharacterEllipsis;
                    AiDetails.Text = $"Kaynak: {ai.Source}"
                                     + (ai.Tokens is long tt ? $" · {tt:N0} token" : "")
                                     + (waiting ? " · Tıkla: pencereye git" : "");
                    AiLimitSummary.Text = summary;
                    AiLimitSummary.Visibility = Visibility.Visible;
                }
                else
                {
                    AiLimitRing.Visibility = Visibility.Collapsed;
                    AiLimitRing.ToolTip = null;
                    AiLimitSummary.Visibility = Visibility.Collapsed;

                    var ago = now - ai.UpdatedAt;
                    AiDetails.FontSize = 13;
                    AiDetails.TextWrapping = TextWrapping.Wrap;
                    AiDetails.TextTrimming = TextTrimming.None;
                    AiDetails.Text = $"Kaynak: {ai.Source} · Son güncelleme: {(ago.TotalSeconds < 60 ? $"{Math.Max(0, (int)ago.TotalSeconds)} sn" : $"{(int)ago.TotalMinutes} dk")} önce"
                                     + (ai.Tokens is long tt ? $" · Toplam {tt:N0} token" : "")
                                     + (waiting ? " · Tıkla: pencereye git" : "");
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
                SetSpinner(running);
                SetAiPulse(waiting);
                panel = AiPanel;
                break;

            case IslandViewKind.Level:
                LevelIcon.Text = v.Level == LevelKind.Brightness ? "\uE706" : v.Value <= 0 ? "\uE74F" : "\uE767";
                LevelText.Text = $"%{Math.Round(v.Value * 100)}";
                double trackWidth = Math.Max(0, IslandLayout.SizeFor(IslandViewKind.Level, false).Width - 16 - 26 - 44 - 20);
                LevelFill.Width = trackWidth * v.Value;
                panel = LevelPanel;
                break;

            case IslandViewKind.Battery:
                int pct = (int)v.Value;
                BatteryIcon.Text = v.Charging ? "\uEA93" : "\uE83F";
                BatteryIcon.Foreground = new SolidColorBrush(v.Charging ? Color.FromRgb(0x6E, 0xE7, 0x9C) : pct <= 20 ? Color.FromRgb(0xFF, 0x7A, 0x7A) : (Color)((SolidColorBrush)Foreground).Color);
                BatteryText.Text = v.Charging ? $"%{pct} · Şarj oluyor" : $"%{pct} · Şarj çıkarıldı";
                panel = BatteryPanel;
                break;
        }

        if (v.Kind != IslandViewKind.Ai)
        {
            SetSpinner(false);
            SetAiPulse(false);
        }
        if (v.Kind != IslandViewKind.Media) SetEqualizer(false);
        Island.Cursor = mainWaiting ? Cursors.Hand : null;

        // Görünmez üst kenar yakalama alanı yalnızca boşta ve fare üstünde değilken etkin.
        bool hoverZoneActive = v.Kind == IslandViewKind.Idle && !_hovered;
        IdleHoverZone.Visibility = hoverZoneActive ? Visibility.Visible : Visibility.Collapsed;
        if (hoverZoneActive != _hoverZoneActive)
        {
            _hoverZoneActive = hoverZoneActive;
            UpdateRegion();
        }

        bool bubbleWaiting = ApplySecondary(v.Secondary, !_hovered, now);
        if (mainWaiting != _mainWaiting || bubbleWaiting != _bubbleWaiting)
        {
            _mainWaiting = mainWaiting;
            _bubbleWaiting = bubbleWaiting;
            ApplyRims();
        }

        if (panel != _shownPanel || kindChanged) ShowPanel(panel);
    }

    // ---------- Boşta genişletilmiş panel: halkalar + CPU/RAM + kart ----------

    void ApplyIdlePanel(IslandView view, DateTime now)
    {
        ApplySystemStats(view.System);

        var sources = CollectIdleSources(view.Limits, view.Usage);
        if (sources.Count == 0)
        {
            if (_sourceColumns.Count > 0)
            {
                _sourceColumns.Clear();
                IdleLimitsColumns.Children.Clear();
            }
            IdleLimitsColumns.Visibility = Visibility.Collapsed;
            IdleEmptyText.Visibility = Visibility.Visible;
            return;
        }

        IdleEmptyText.Visibility = Visibility.Collapsed;
        IdleLimitsColumns.Visibility = Visibility.Visible;

        if (!SourcesMatchColumns(sources))
            RebuildSourceColumns(sources);

        for (int i = 0; i < sources.Count; i++)
        {
            string src = sources[i];
            var col = _sourceColumns[i];
            var limit = view.Limits?.FirstOrDefault(l => string.Equals(l.Source, src, StringComparison.OrdinalIgnoreCase));
            var usage = view.Usage?.FirstOrDefault(u => string.Equals(u.Source, src, StringComparison.OrdinalIgnoreCase));
            var primary = limit?.Primary;
            var periodUsage = usage?.For(_settings.Period);

            col.Ring.Update(src, primary?.UsedPercent, _settings.LightGlass, showIcon: true);

            col.MainText.Text = _settings.RingDisplay switch
            {
                RingDisplay.Tokens => periodUsage != null ? TokenFormatter.Format(periodUsage.Tokens) : "—",
                RingDisplay.Cost => periodUsage?.CostUsd is decimal cost ? UsageFormatter.Cost(cost) : "—",
                _ => primary != null ? LimitFormatter.Percent(primary.UsedPercent) : "—",
            };

            col.SubText.Text = _settings.RingDisplay == RingDisplay.Percent
                ? (primary != null ? LimitFormatter.Remaining(primary.ResetsAtUtc, now) : "")
                : UsageFormatter.PeriodName(_settings.Period);
        }
    }

    static List<string> CollectIdleSources(IReadOnlyList<SourceLimits>? limits, IReadOnlyList<SourceUsage>? usage)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>(3);
        if (limits != null)
        {
            for (int i = 0; i < limits.Count; i++)
            {
                var s = limits[i].Source;
                if (!string.IsNullOrWhiteSpace(s) && seen.Add(s))
                    result.Add(s);
            }
        }
        if (usage != null)
        {
            for (int i = 0; i < usage.Count; i++)
            {
                var s = usage[i].Source;
                if (!string.IsNullOrWhiteSpace(s) && seen.Add(s))
                    result.Add(s);
            }
        }
        result.Sort(StringComparer.OrdinalIgnoreCase);
        if (result.Count > 3)
            result.RemoveRange(3, result.Count - 3);
        return result;
    }

    bool SourcesMatchColumns(List<string> sources)
    {
        if (_sourceColumns.Count != sources.Count) return false;
        for (int i = 0; i < sources.Count; i++)
            if (!string.Equals(_sourceColumns[i].Source, sources[i], StringComparison.OrdinalIgnoreCase))
                return false;
        return true;
    }

    void RebuildSourceColumns(List<string> sources)
    {
        _sourceColumns.Clear();
        IdleLimitsColumns.Children.Clear();

        foreach (var src in sources)
        {
            var ring = new LimitRing(30, 3)
            {
                HorizontalAlignment = HorizontalAlignment.Center,
            };

            var mainText = new TextBlock
            {
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 3, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis,
            };

            var subText = new TextBlock
            {
                FontSize = 9.5,
                Opacity = 0.65,
                MinHeight = 13,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };

            var stack = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            stack.Children.Add(ring);
            stack.Children.Add(mainText);
            stack.Children.Add(subText);

            var root = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(3, 6, 3, 5),
                Margin = new Thickness(2, 0, 2, 0),
                MinWidth = 58,
                MaxWidth = 66,
                Background = Brushes.Transparent,
                Child = stack,
            };

            string capturedSource = src;
            root.MouseEnter += (_, _) => OnSourceColumnMouseEnter(capturedSource);
            root.MouseLeave += (_, _) => OnSourceColumnMouseLeave();

            _sourceColumns.Add(new SourceColumnVisual(src, root, ring, mainText, subText));
            IdleLimitsColumns.Children.Add(root);
        }

        UpdateColumnHoverStyles();
    }

    void UpdateColumnHoverStyles()
    {
        var hoverBrush = _settings.LightGlass ? ColumnHoverLightBrush : ColumnHoverDarkBrush;
        for (int i = 0; i < _sourceColumns.Count; i++)
        {
            var col = _sourceColumns[i];
            bool active = _hoveredSource != null && string.Equals(col.Source, _hoveredSource, StringComparison.OrdinalIgnoreCase);
            col.Root.Background = active ? hoverBrush : Brushes.Transparent;
        }
    }

    void ApplySystemStats(SystemStats? stats)
    {
        if (stats == null)
        {
            SystemStatsPanel.Visibility = Visibility.Collapsed;
            _systemSignature = null;
            return;
        }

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

        SystemStatsDivider.Background = light ? DividerLightBrush : DividerDarkBrush;

        CpuTrackBg.Background = trackBrush;
        CpuBarFill.Background = cpu >= 85.0 ? ErrorBrush : normalFill;
        CpuBarFill.Width = SystemBarWidth * (cpu / 100.0);
        CpuPercentText.Text = $"%{cpuInt}";

        RamTrackBg.Background = trackBrush;
        RamBarFill.Background = ram >= 85.0 ? ErrorBrush : normalFill;
        RamBarFill.Width = SystemBarWidth * (ram / 100.0);
        RamPercentText.Text = $"%{ramInt}";
        RamRow.ToolTip = $"{usedGb} / {totalGb} GB";
    }

    bool UpdateHoverCardContent(string source, IslandView view, DateTime now)
    {
        var limit = view.Limits?.FirstOrDefault(l => string.Equals(l.Source, source, StringComparison.OrdinalIgnoreCase));
        var usage = view.Usage?.FirstOrDefault(u => string.Equals(u.Source, source, StringComparison.OrdinalIgnoreCase));
        if (limit == null && usage == null) return false;

        string? fiveHourText = limit?.FiveHour is { } f
            ? $"5 sa {LimitFormatter.Percent(f.UsedPercent)} · {LimitFormatter.Remaining(f.ResetsAtUtc, now)}"
            : null;
        string? weekText = limit?.Week is { } w
            ? $"Hafta {LimitFormatter.Percent(w.UsedPercent)} · {LimitFormatter.Remaining(w.ResetsAtUtc, now)}"
            : null;

        string? usageText = null;
        if (usage != null)
        {
            var p = usage.For(_settings.Period);
            usageText = $"{UsageFormatter.PeriodName(_settings.Period)}: {TokenFormatter.Format(p.Tokens)} token";
            if (p.CostUsd is decimal cost)
                usageText += $" · {UsageFormatter.Cost(cost)}";
        }

        string sig = $"{source}|{_settings.LightGlass}|{fiveHourText}|{weekText}|{usageText}";
        if (sig == _cardSignature) return true;
        _cardSignature = sig;

        SourceIcons.ApplyTo(source, CardHeaderIcon, CardHeaderFallback, SourceIcons.BrushFor(source), 14);
        CardHeaderName.Text = source;

        SetCardRow(CardRowFiveHour, fiveHourText);
        SetCardRow(CardRowWeek, weekText);
        SetCardRow(CardRowUsage, usageText);
        return true;
    }

    static void SetCardRow(TextBlock row, string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            row.Visibility = Visibility.Collapsed;
            row.Text = "";
        }
        else
        {
            row.Text = text;
            row.Visibility = Visibility.Visible;
        }
    }

    double? ComputeColumnCenterX(string source)
    {
        for (int i = 0; i < _sourceColumns.Count; i++)
        {
            var col = _sourceColumns[i];
            if (!string.Equals(col.Source, source, StringComparison.OrdinalIgnoreCase)) continue;
            if (col.Root.ActualWidth <= 0 || !col.Root.IsLoaded) return null;
            return col.Root.TranslatePoint(new Point(col.Root.ActualWidth / 2.0, 0), RootCanvas).X;
        }
        return null;
    }

    void ClearHoverCardState()
    {
        _cardCloseTimer.Stop();
        if (_hoveredSource != null)
        {
            _hoveredSource = null;
            UpdateColumnHoverStyles();
        }
    }

    bool ApplySecondary(IslandSecondary? secondary, bool visible, DateTime now)
    {
        if (!visible || secondary == null)
        {
            SetBubbleSpinner(false);
            SetBubblePulse(false);
            Bubble.ToolTip = null;
            Bubble.Cursor = null;
            return false;
        }

        if (secondary.Ai is { } ai)
        {
            bool running = ai.State == AiState.Running;
            bool waiting = ai.State == AiState.Waiting;
            BubbleMedia.Visibility = Visibility.Collapsed;
            BubbleLimits.Visibility = Visibility.Collapsed;
            BubbleAi.Visibility = Visibility.Visible;
            Bubble.Cursor = Cursors.Hand;
            BubbleAiSpinner.Stroke = SourceIcons.BrushFor(ai.Source);
            BubbleAiSpinner.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
            BubbleAiIcon.Visibility = waiting ? Visibility.Visible : Visibility.Collapsed;
            string text = !string.IsNullOrWhiteSpace(ai.Text) ? ai.Text : ai.State switch
            {
                AiState.Running => "çalışıyor",
                AiState.Waiting => "onay bekliyor",
                AiState.Done => "bitti",
                _ => "hata",
            };
            Bubble.ToolTip = $"{ai.Source}: {text}";
            SetBubbleSpinner(running);
            SetBubblePulse(waiting);
            return waiting;
        }

        if (secondary.Media is { } media)
        {
            BubbleAi.Visibility = Visibility.Collapsed;
            BubbleLimits.Visibility = Visibility.Collapsed;
            BubbleMedia.Visibility = Visibility.Visible;
            Bubble.Cursor = Cursors.Hand;
            Bubble.ToolTip = string.IsNullOrWhiteSpace(media.Title) ? "Oynat / Duraklat" : media.Title;
            SetBubbleSpinner(false);
            SetBubblePulse(false);
            return false;
        }

        if (secondary.Limits is { Count: > 0 } || secondary.Usage is { Count: > 0 })
        {
            // Limiti olanlar yüzdeyle, limiti bilinmeyenler bugünkü tokenle; kaynak adına göre sıralı.
            var active = new List<(string Source, SourceLimits? Limit, SourceUsage? Usage)>();
            foreach (var l in secondary.Limits ?? []) if (l.Primary != null) active.Add((l.Source, l, null));
            foreach (var u in secondary.Usage ?? []) active.Add((u.Source, null, u));
            active.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Source, b.Source));
            if (active.Count > IslandLayout.MaxLimitBubbleCount) active.RemoveRange(IslandLayout.MaxLimitBubbleCount, active.Count - IslandLayout.MaxLimitBubbleCount);

            if (active.Count > 0)
            {
                BubbleAi.Visibility = Visibility.Collapsed;
                BubbleMedia.Visibility = Visibility.Collapsed;
                BubbleLimits.Visibility = Visibility.Visible;
                Bubble.ToolTip = null;
                Bubble.Cursor = null;
                SetBubbleSpinner(false);
                SetBubblePulse(false);
                ApplyBubbleLimits(active, now);
                return false;
            }
        }

        SetBubbleSpinner(false);
        SetBubblePulse(false);
        Bubble.ToolTip = null;
        Bubble.Cursor = null;
        return false;
    }

    void ApplyBubbleLimits(List<(string Source, SourceLimits? Limit, SourceUsage? Usage)> active, DateTime now)
    {
        bool match = _bubbleLimitRings.Count == active.Count;
        if (match)
        {
            for (int i = 0; i < active.Count; i++)
            {
                if (!string.Equals(_bubbleLimitRings[i].Source, active[i].Source, StringComparison.OrdinalIgnoreCase))
                {
                    match = false;
                    break;
                }
            }
        }

        if (!match)
        {
            _bubbleLimitRings.Clear();
            BubbleLimits.Children.Clear();
            for (int i = 0; i < active.Count; i++)
            {
                var ring = new LimitRing(IslandLayout.LimitBubbleRingSize, 2.5)
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = i == 0 ? default : new Thickness(IslandLayout.LimitBubbleRingGap, 0, 0, 0),
                };
                _bubbleLimitRings.Add(new BubbleLimitVisual(active[i].Source, ring));
                BubbleLimits.Children.Add(ring);
            }
        }

        for (int i = 0; i < active.Count; i++)
        {
            var ring = _bubbleLimitRings[i].Ring;
            string tip;
            if (active[i].Limit is { } limit)
            {
                double remaining = limit.Primary!.RemainingPercent;
                ring.UpdateRemaining(limit.Source, remaining, _settings.LightGlass);
                tip = $"{limit.Source}: kalan {LimitFormatter.Percent(remaining)} · {LimitFormatter.Summary(limit, now)}";
            }
            else
            {
                var usage = active[i].Usage!;
                ring.UpdateTokens(usage.Source, TokenFormatter.Compact(usage.Today.Tokens), _settings.LightGlass);
                tip = $"{usage.Source}: bugün {TokenFormatter.Format(usage.Today.Tokens)} token (limit bilgisi yok)";
            }
            if (!string.Equals(ring.ToolTip as string, tip, StringComparison.Ordinal))
                ring.ToolTip = tip;
        }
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
        if (panel == null) return;
        panel.Visibility = Visibility.Visible;
        panel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220))
        {
            BeginTime = TimeSpan.FromMilliseconds(60),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
    }

    public void SetArtwork(BitmapSource? image)
    {
        Brush? brush = image == null ? null : new ImageBrush(image) { Stretch = Stretch.UniformToFill };
        ArtSmall.Background = brush;
        ArtLarge.Background = brush;
        ArtBubble.Background = brush;
    }

    // ---------- Küçük animasyonlar (yalnızca görünürken çalışır) ----------

    bool _spinning, _eqRunning, _aiPulsing, _bubbleSpinning, _bubblePulsing;

    void SetSpinner(bool on)
    {
        if (on == _spinning) return;
        _spinning = on;
        SpinnerRotate.BeginAnimation(RotateTransform.AngleProperty,
            on ? new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1)) { RepeatBehavior = RepeatBehavior.Forever } : null);
    }

    void SetAiPulse(bool on)
    {
        if (on == _aiPulsing) return;
        _aiPulsing = on;
        AiIcon.BeginAnimation(OpacityProperty, on ? MakePulseAnimation() : null);
    }

    void SetBubbleSpinner(bool on)
    {
        if (on == _bubbleSpinning) return;
        _bubbleSpinning = on;
        BubbleSpinnerRotate.BeginAnimation(RotateTransform.AngleProperty,
            on ? new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1)) { RepeatBehavior = RepeatBehavior.Forever } : null);
    }

    void SetBubblePulse(bool on)
    {
        if (on == _bubblePulsing) return;
        _bubblePulsing = on;
        BubbleAiIcon.BeginAnimation(OpacityProperty, on ? MakePulseAnimation() : null);
    }

    static DoubleAnimation MakePulseAnimation() => new(1.0, 0.45, TimeSpan.FromSeconds(0.9))
    {
        AutoReverse = true,
        RepeatBehavior = RepeatBehavior.Forever,
        EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
    };

    void SetEqualizer(bool on)
    {
        if (on == _eqRunning) return;
        _eqRunning = on;
        var bars = Equalizer.Children.OfType<Rectangle>().ToArray();
        double[] periods = { 0.42, 0.55, 0.36, 0.48 };
        for (int i = 0; i < bars.Length; i++)
        {
            var st = (ScaleTransform)bars[i].RenderTransform;
            st.BeginAnimation(ScaleTransform.ScaleYProperty, on
                ? new DoubleAnimation(0.25, 1.0, TimeSpan.FromSeconds(periods[i])) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() }
                : null);
        }
    }

    // ---------- Boyut animasyonu, metaball geometrisi ve pencere bölgesi ----------

    void SetTarget(double w, double h, double b, double bw, double cardH, double cardX)
    {
        // Kapalıdan açılırken kart doğrudan ilgili sütunun altından aksın; açıkken yatayda kayarak geçsin.
        if (cardH >= 1 && _curCardH < 1)
            _curCardX = cardX;
        if (cardH < 1)
            cardX = _curCardX;

        if (w == _targetW && h == _targetH && b == _targetB && bw == _targetBW
            && cardH == _targetCardH && Math.Abs(cardX - _targetCardX) < 0.5)
            return;

        _targetW = w;
        _targetH = h;
        _targetB = b;
        _targetBW = bw;
        _targetCardH = cardH;
        _targetCardX = cardX;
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
        _curB += (_targetB - _curB) * k;
        _curBW += (_targetBW - _curBW) * k;
        _curCardH += (_targetCardH - _curCardH) * k;
        _curCardX += (_targetCardX - _curCardX) * k;

        bool done = Math.Abs(_targetW - _curW) < 0.5
                 && Math.Abs(_targetH - _curH) < 0.5
                 && Math.Abs(_targetB - _curB) < 0.5
                 && Math.Abs(_targetBW - _curBW) < 0.5
                 && Math.Abs(_targetCardH - _curCardH) < 0.5
                 && Math.Abs(_targetCardX - _curCardX) < 0.5;
        if (done)
        {
            _curW = _targetW;
            _curH = _targetH;
            _curB = _targetB;
            _curBW = _targetBW;
            _curCardH = _targetCardH;
            _curCardX = _targetCardX;
        }

        ApplySize();
        if (done)
        {
            CompositionTarget.Rendering -= OnRendering;
            _animating = false;
        }
    }

    void ApplySize()
    {
        var layout = Metaball.ComputeLayout(
            Width, TopMargin, _curW, _curH, MaxRadius,
            _curB, IslandLayout.BubbleSize, IslandLayout.BubbleGap,
            _curCardH, IslandLayout.CardHeight, IslandLayout.CardWidth,
            IslandLayout.CardRadius, IslandLayout.CardGap, _curCardX,
            bubbleWidth: _curBW);
        var geo = Metaball.BuildGeometry(layout);
        _lastLayout = layout;
        _currentGeometry = geo;

        ShapeFill.Data = geo;
        ShapeSheen.Data = geo;
        ShapeRim.Data = geo;
        // 2 px çizgiyi şekle kırpmak tam 1 px iç kenar ışığı verir (pencere bölgesi tarafından kesilmez).
        ShapeRim.Clip = geo;
        HairlineFill.Data = geo;

        // İnce çizgi (6 px) ile cam hap (>= 16 px) arasında yumuşak geçiş.
        double hairlineT = Math.Clamp((16.0 - _curH) / 10.0, 0.0, 1.0);
        double glassT = 1.0 - hairlineT;
        var glassVis = glassT > 0.001 ? Visibility.Visible : Visibility.Collapsed;
        ShapeFill.Opacity = glassT;
        ShapeSheen.Opacity = glassT;
        ShapeRim.Opacity = glassT;
        ShapeFill.Visibility = glassVis;
        ShapeSheen.Visibility = glassVis;
        ShapeRim.Visibility = glassVis;

        HairlineFill.Opacity = hairlineT;
        HairlineFill.Visibility = hairlineT > 0.001 ? Visibility.Visible : Visibility.Collapsed;

        Canvas.SetLeft(Island, layout.PillX);
        Canvas.SetTop(Island, layout.PillY);
        Island.Width = layout.PillWidth;
        Island.Height = layout.PillHeight;

        if (_curB >= 1)
        {
            Canvas.SetLeft(Bubble, layout.BubbleX);
            Canvas.SetTop(Bubble, layout.BubbleY);
            Bubble.Width = layout.BubbleWidth;
            Bubble.Height = layout.BubbleHeight;
            BubbleBody.Opacity = Math.Clamp((_curB - 18) / 16.0, 0, 1);
            Bubble.IsHitTestVisible = _curB >= 20;
            Bubble.Visibility = Visibility.Visible;
        }
        else
        {
            Bubble.Visibility = Visibility.Collapsed;
            Bubble.IsHitTestVisible = false;
        }

        if (layout.HasCard)
        {
            Canvas.SetLeft(HoverCard, layout.CardX);
            Canvas.SetTop(HoverCard, layout.CardY);
            HoverCard.Width = layout.CardWidth;
            HoverCard.Height = layout.CardHeight;
            HoverCardBody.Opacity = Math.Clamp((_curCardH - 24) / 48.0, 0, 1);
            HoverCard.IsHitTestVisible = _curCardH >= 32;
            HoverCard.Visibility = Visibility.Visible;

            if (layout.HasCardNeck)
            {
                double pillBottom = layout.PillY + layout.PillHeight;
                Canvas.SetLeft(CardNeckHitZone, layout.NeckX - 30);
                Canvas.SetTop(CardNeckHitZone, pillBottom - 2);
                CardNeckHitZone.Width = 60;
                CardNeckHitZone.Height = Math.Max(2, layout.CardY - pillBottom + 4);
                CardNeckHitZone.Visibility = Visibility.Visible;
            }
            else
            {
                CardNeckHitZone.Visibility = Visibility.Collapsed;
            }
        }
        else
        {
            HoverCard.Visibility = Visibility.Collapsed;
            HoverCard.IsHitTestVisible = false;
            CardNeckHitZone.Visibility = Visibility.Collapsed;
        }

        UpdateRegion();
    }

    void UpdateRegion(bool force = false)
    {
        if (_hwnd == IntPtr.Zero || _currentGeometry == null) return;
        var target = PresentationSource.FromVisual(this)?.CompositionTarget;
        double scaleX = target?.TransformToDevice.M11 ?? 1.0;
        double scaleY = target?.TransformToDevice.M22 ?? 1.0;

        var key = (_curW, _curH, _curB, _curBW, _curCardH, _curCardX, _hoverZoneActive, scaleX, scaleY);
        if (!force && _lastRegionKey == key) return;
        _lastRegionKey = key;

        Rect? hoverRect = _hoverZoneActive
            ? new Rect((Width - IslandLayout.IdleHoverWidth) / 2.0, 0, IslandLayout.IdleHoverWidth, IslandLayout.IdleHoverHeight)
            : null;
        Glass.SetGeometryRegion(_hwnd, _currentGeometry, scaleX, scaleY, hoverRect);
    }

    // ---------- Ayarlar paneli açma / kapama ----------

    void SettingsButton_Click(object sender, RoutedEventArgs e)
    {
        _settingsOpen = true;
        _settingsLeaveTimer.Stop();
        _hoverLeaveTimer.Stop();
        ClearHoverCardState();
        SettingsView.Sync(_settings);
        Refresh();
    }

    void CloseSettings()
    {
        if (!_settingsOpen) return;
        _settingsOpen = false;
        _settingsLeaveTimer.Stop();
        _hovered = Island.IsMouseOver;
        _hoveredFromZone = false;
        ClearHoverCardState();
        Refresh();
    }

    // ---------- Fare ----------

    void IdleHoverZone_MouseEnter(object sender, MouseEventArgs e)
    {
        _hoverLeaveTimer.Stop();
        _hovered = true;
        _hoveredFromZone = true;
        Refresh();
    }

    void Island_MouseEnter(object sender, MouseEventArgs e)
    {
        _hoverLeaveTimer.Stop();
        if (_settingsOpen)
        {
            _settingsLeaveTimer.Stop();
            return;
        }
        _hovered = true;
        _hoveredFromZone = false;
        Refresh();
    }

    void Island_MouseLeave(object sender, MouseEventArgs e)
    {
        if (_settingsOpen)
        {
            _settingsLeaveTimer.Stop();
            _settingsLeaveTimer.Start();
            return;
        }

        if (_hoveredSource != null || _curCardH >= 1)
        {
            _cardCloseTimer.Stop();
            _cardCloseTimer.Start();
            _hoverLeaveTimer.Stop();
            _hoverLeaveTimer.Start();
            return;
        }

        _hovered = false;
        _hoveredFromZone = false;
        Refresh();
    }

    void OnSourceColumnMouseEnter(string source)
    {
        if (_settingsOpen) return;
        _hoverLeaveTimer.Stop();
        _cardCloseTimer.Stop();
        _hovered = true;
        _hoveredFromZone = false;
        if (!string.Equals(_hoveredSource, source, StringComparison.OrdinalIgnoreCase))
        {
            _hoveredSource = source;
            _cardSignature = null;
            UpdateColumnHoverStyles();
        }
        Refresh();
    }

    void OnSourceColumnMouseLeave()
    {
        if (_settingsOpen) return;
        _cardCloseTimer.Stop();
        _cardCloseTimer.Start();
    }

    void CardArea_MouseEnter(object sender, MouseEventArgs e)
    {
        if (_settingsOpen) return;
        _hoverLeaveTimer.Stop();
        _cardCloseTimer.Stop();
        _hovered = true;
        _hoveredFromZone = false;
    }

    void CardArea_MouseLeave(object sender, MouseEventArgs e)
    {
        if (_settingsOpen) return;
        _cardCloseTimer.Stop();
        _cardCloseTimer.Start();
        _hoverLeaveTimer.Stop();
        _hoverLeaveTimer.Start();
    }

    void Island_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_settingsOpen || IsInsideButton(e.OriginalSource as DependencyObject)) return;
        if (_view.Kind == IslandViewKind.Ai && _view.Ai is { } ai)
        {
            AiActivated?.Invoke(ai);
            e.Handled = true;
        }
    }

    void Bubble_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_settingsOpen || _view.Secondary is not { } sec) return;
        if (sec.Ai is { } ai)
        {
            AiActivated?.Invoke(ai);
            e.Handled = true;
        }
        else if (sec.Media != null)
        {
            PlayPauseRequested?.Invoke();
            e.Handled = true;
        }
    }

    static bool IsInsideButton(DependencyObject? source)
    {
        while (source != null)
        {
            if (source is ButtonBase) return true;
            source = source is Visual or Visual3D
                ? VisualTreeHelper.GetParent(source)
                : LogicalTreeHelper.GetParent(source);
        }
        return false;
    }

    void PlayPause_Click(object sender, RoutedEventArgs e) => PlayPauseRequested?.Invoke();
    void Next_Click(object sender, RoutedEventArgs e) => NextRequested?.Invoke();
    void Previous_Click(object sender, RoutedEventArgs e) => PreviousRequested?.Invoke();
}
