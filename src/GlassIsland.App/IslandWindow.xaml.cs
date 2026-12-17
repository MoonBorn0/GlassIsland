using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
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

    static readonly SolidColorBrush DoneBrush = Frozen(Color.FromRgb(0x6E, 0xE7, 0x9C));
    static readonly SolidColorBrush ErrorBrush = Frozen(Color.FromRgb(0xFF, 0x7A, 0x7A));
    static readonly SolidColorBrush WaitingBrush = Frozen(Color.FromRgb(0xFF, 0xB5, 0x47));
    static readonly SolidColorBrush FallbackHairlineDark = Frozen(Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush FallbackHairlineLight = Frozen(Color.FromArgb(0xE6, 0x1C, 0x1E, 0x24));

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
    double _curB, _targetB;
    bool _animating, _hovered, _hoveredFromZone, _hoverZoneActive, _hiddenForFullscreen, _mainWaiting, _bubbleWaiting;
    TimeSpan _lastFrame;
    IslandView _view = new(IslandViewKind.Idle);
    FrameworkElement? _shownPanel;
    PathGeometry? _currentGeometry;
    IslandGeometryLayout _lastLayout;
    (double W, double H, double B, bool HoverZone, double ScaleX, double ScaleY)? _lastRegionKey;
    string? _limitsSignature;
    readonly Brush? _normalRimBrush;
    readonly Brush _waitingRimDark;
    readonly Brush _waitingRimLight;
    readonly Brush _hairlineDark;
    readonly Brush _hairlineLight;
    readonly DispatcherTimer _tick;
    int _tickCount;

    public IslandWindow(AppSettings settings)
    {
        _settings = settings;
        InitializeComponent();

        var (initW, initH) = IslandLayout.SizeFor(IslandViewKind.Idle, false);
        _curW = _targetW = initW;
        _curH = _targetH = initH;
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

        SourceInitialized += OnSourceInitialized;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.BeginInvoke(PositionWindow);
        _tick = new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Background, (_, _) => OnTick(), Dispatcher);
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
        _limitsSignature = null;
        ApplyRims();
        if (_hwnd != IntPtr.Zero) Refresh();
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
        ApplyView(v, now, kindChanged);
        var (w, h) = IslandLayout.SizeFor(v.Kind, _hovered);
        double b = v.Secondary != null && !_hovered ? IslandLayout.BubbleSize : 0;
        SetTarget(w, h, b);
    }

    void OnTick()
    {
        // Üst kenardaki görünmez bölgeden açıldıysa ve fare adaya girmeden uzaklaştıysa kapat.
        if (_hovered && _hoveredFromZone && !_animating && !Island.IsMouseOver && !IsCursorInExpandedTopBand())
        {
            _hovered = false;
            _hoveredFromZone = false;
        }
        // Süresi dolan ses/pil/yapay zeka görünümleri için yeniden değerlendir.
        Refresh();
        if (++_tickCount % 5 == 0) CheckFullscreen();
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

    void ApplyView(IslandView v, DateTime now, bool kindChanged)
    {
        FrameworkElement? panel = null;
        bool mainWaiting = false;
        switch (v.Kind)
        {
            case IslandViewKind.Idle:
                if (_hovered)
                {
                    ApplyIdleLimits(v.Limits, now);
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
                    AiLimitRing.Update(aiLimit.Source, primary.UsedPercent, _settings.LightGlass, showInitial: false);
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

        bool bubbleWaiting = ApplySecondary(v.Secondary, !_hovered);
        if (mainWaiting != _mainWaiting || bubbleWaiting != _bubbleWaiting)
        {
            _mainWaiting = mainWaiting;
            _bubbleWaiting = bubbleWaiting;
            ApplyRims();
        }

        if (panel != _shownPanel || kindChanged) ShowPanel(panel);
    }

    void ApplyIdleLimits(IReadOnlyList<SourceLimits>? limits, DateTime now)
    {
        var items = limits?.Where(l => l.Primary != null).Take(3).ToList();
        if (items == null || items.Count == 0)
        {
            if (_limitsSignature == "EMPTY") return;
            _limitsSignature = "EMPTY";
            IdleLimitsColumns.Children.Clear();
            IdleLimitsColumns.Visibility = Visibility.Collapsed;
            IdleEmptyText.Visibility = Visibility.Visible;
            return;
        }

        // 200 ms'lik zamanlayıcıda değerler değişmediyse görsel ağacı yeniden kurma.
        var sig = new StringBuilder();
        sig.Append(_settings.LightGlass ? 'L' : 'D');
        var formatted = new List<(SourceLimits Limit, LimitWindow Primary, string Pct, string Rem, string Summary)>(items.Count);
        foreach (var l in items)
        {
            var primary = l.Primary!;
            string pct = LimitFormatter.Percent(primary.UsedPercent);
            string rem = LimitFormatter.Remaining(primary.ResetsAtUtc, now);
            string summary = LimitFormatter.Summary(l, now);
            formatted.Add((l, primary, pct, rem, summary));
            sig.Append('|').Append(l.Source).Append(':').Append(Math.Round(primary.UsedPercent, 1))
               .Append(':').Append(pct).Append(':').Append(rem).Append(':').Append(summary);
        }

        string sigStr = sig.ToString();
        if (sigStr == _limitsSignature) return;
        _limitsSignature = sigStr;

        IdleEmptyText.Visibility = Visibility.Collapsed;
        IdleLimitsColumns.Visibility = Visibility.Visible;
        IdleLimitsColumns.Children.Clear();

        foreach (var (l, primary, pct, rem, summary) in formatted)
        {
            var col = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MinWidth = 74,
                MaxWidth = 92,
                Margin = new Thickness(6, 0, 6, 0),
                Background = Brushes.Transparent,
                ToolTip = $"{l.Source}: {summary}",
            };

            var ring = new LimitRing(30, 3)
            {
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            ring.Update(l.Source, primary.UsedPercent, _settings.LightGlass, showInitial: true);

            var pctBlock = new TextBlock
            {
                Text = pct,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 0),
            };

            var remBlock = new TextBlock
            {
                Text = rem,
                FontSize = 10,
                Opacity = 0.65,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };

            col.Children.Add(ring);
            col.Children.Add(pctBlock);
            col.Children.Add(remBlock);
            IdleLimitsColumns.Children.Add(col);
        }
    }

    bool ApplySecondary(IslandSecondary? secondary, bool visible)
    {
        if (!visible || secondary == null)
        {
            SetBubbleSpinner(false);
            SetBubblePulse(false);
            Bubble.ToolTip = null;
            return false;
        }

        if (secondary.Ai is { } ai)
        {
            bool running = ai.State == AiState.Running;
            bool waiting = ai.State == AiState.Waiting;
            BubbleMedia.Visibility = Visibility.Collapsed;
            BubbleAi.Visibility = Visibility.Visible;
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
            BubbleMedia.Visibility = Visibility.Visible;
            Bubble.ToolTip = string.IsNullOrWhiteSpace(media.Title) ? "Oynat / Duraklat" : media.Title;
            SetBubbleSpinner(false);
            SetBubblePulse(false);
            return false;
        }

        SetBubbleSpinner(false);
        SetBubblePulse(false);
        Bubble.ToolTip = null;
        return false;
    }

    void ShowPanel(FrameworkElement? panel)
    {
        foreach (var p in new FrameworkElement[] { IdleLimitsPanel, MediaCompact, MediaExpanded, AiPanel, LevelPanel, BatteryPanel })
        {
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

    void SetTarget(double w, double h, double b)
    {
        if (w == _targetW && h == _targetH && b == _targetB) return;
        _targetW = w; _targetH = h; _targetB = b;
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
        bool done = Math.Abs(_targetW - _curW) < 0.5
                 && Math.Abs(_targetH - _curH) < 0.5
                 && Math.Abs(_targetB - _curB) < 0.5;
        if (done) { _curW = _targetW; _curH = _targetH; _curB = _targetB; }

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
            _curB, IslandLayout.BubbleSize, IslandLayout.BubbleGap);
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
            Canvas.SetLeft(Bubble, layout.BubbleCenter.X - _curB / 2.0);
            Canvas.SetTop(Bubble, layout.BubbleCenter.Y - _curB / 2.0);
            Bubble.Width = _curB;
            Bubble.Height = _curB;
            BubbleBody.Opacity = Math.Clamp((_curB - 18) / 16.0, 0, 1);
            Bubble.IsHitTestVisible = _curB >= 20;
            Bubble.Visibility = Visibility.Visible;
        }
        else
        {
            Bubble.Visibility = Visibility.Collapsed;
            Bubble.IsHitTestVisible = false;
        }

        UpdateRegion();
    }

    void UpdateRegion(bool force = false)
    {
        if (_hwnd == IntPtr.Zero || _currentGeometry == null) return;
        var target = PresentationSource.FromVisual(this)?.CompositionTarget;
        double scaleX = target?.TransformToDevice.M11 ?? 1.0;
        double scaleY = target?.TransformToDevice.M22 ?? 1.0;

        var key = (_curW, _curH, _curB, _hoverZoneActive, scaleX, scaleY);
        if (!force && _lastRegionKey == key) return;
        _lastRegionKey = key;

        Rect? hoverRect = _hoverZoneActive
            ? new Rect((Width - IslandLayout.IdleHoverWidth) / 2.0, 0, IslandLayout.IdleHoverWidth, IslandLayout.IdleHoverHeight)
            : null;
        Glass.SetGeometryRegion(_hwnd, _currentGeometry, scaleX, scaleY, hoverRect);
    }

    // ---------- Fare ----------

    void IdleHoverZone_MouseEnter(object sender, MouseEventArgs e)
    {
        _hovered = true;
        _hoveredFromZone = true;
        Refresh();
    }

    void Island_MouseEnter(object sender, MouseEventArgs e)
    {
        _hovered = true;
        _hoveredFromZone = false;
        Refresh();
    }

    void Island_MouseLeave(object sender, MouseEventArgs e)
    {
        _hovered = false;
        _hoveredFromZone = false;
        Refresh();
    }

    void Island_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (IsInsideButton(e.OriginalSource as DependencyObject)) return;
        if (_view.Kind == IslandViewKind.Ai && _view.Ai is { } ai)
        {
            AiActivated?.Invoke(ai);
            e.Handled = true;
        }
    }

    void Bubble_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_view.Secondary is not { } sec) return;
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
