using System;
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
using GlassIsland.Core;

namespace GlassIsland.App;

public partial class IslandWindow : Window
{
    const double TopMargin = 4;
    const double MaxRadius = 22;

    static readonly SolidColorBrush DoneBrush = Frozen(Color.FromRgb(0x6E, 0xE7, 0x9C));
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
    static readonly SolidColorBrush FallbackHairlineDark = Frozen(Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush FallbackHairlineLight = Frozen(Color.FromArgb(0xE6, 0x1C, 0x1E, 0x24));

    enum RimAccent { Normal, Orange, Green }

    public IslandStateMachine Machine { get; } = new();

    public event Action? PlayPauseRequested;
    public event Action? NextRequested;
    public event Action? PreviousRequested;

    // Başlatıcının medya düğmeleri aynı olayları kullanır.
    public void RequestPlayPause() => PlayPauseRequested?.Invoke();
    public void RequestNext() => NextRequested?.Invoke();
    public void RequestPrevious() => PreviousRequested?.Invoke();

    /// <summary>Çalan medyanın kapak resmi (yoksa null).</summary>
    public BitmapSource? Artwork { get; private set; }
    /// <summary>Kullanıcı adadaki yapay zeka durumuna tıkladı (ör. Claude penceresini öne getirmek için).</summary>
    public event Action<AiStatus>? AiActivated;

    AppSettings _settings;
    IntPtr _hwnd;
    double _curW, _curH, _targetW, _targetH;
    double _curB, _targetB;
    bool _animating, _hovered, _hiddenForFullscreen;
    RimAccent _rimAccent;
    TimeSpan _lastFrame;
    IslandView _view = new(IslandViewKind.Idle);
    FrameworkElement? _shownPanel;
    readonly FrameworkElement[] _panels;
    PathGeometry? _currentGeometry;
    (double W, double H, double B, double ScaleX, double ScaleY)? _lastRegionKey;
    readonly Brush? _normalRimBrush;
    readonly Brush _waitingRimDark;
    readonly Brush _waitingRimLight;
    readonly Brush _hairlineDark;
    readonly Brush _hairlineLight;
    readonly DispatcherTimer _tick;
    int _tickCount;
    // Fare ayrıldı mı diye bakan kısa zamanlayıcı (bkz. Island_MouseLeave).
    readonly DispatcherTimer _leaveCheck = new() { Interval = TimeSpan.FromMilliseconds(40) };
    DateTime? _outsideSince;

    public IslandWindow(AppSettings settings)
    {
        _settings = settings;
        Machine.DoNotDisturb = settings.DoNotDisturb;
        InitializeComponent();

        _panels = new FrameworkElement[]
        {
            MediaCompact, MediaExpanded, AiPanel, LevelPanel, BatteryPanel, LimitAlertPanel
        };

        var (initW, initH) = IslandLayout.SizeFor(IslandViewKind.Idle, false);
        _curW = _targetW = initW;
        _curH = _targetH = initH;

        _normalRimBrush = ShapeRim.Stroke;
        _waitingRimDark = TryFindResource("WaitingRimBrush") as Brush ?? WaitingBrush;
        _waitingRimLight = TryFindResource("WaitingRimBrushLight") as Brush ?? WaitingBrush;
        _hairlineDark = TryFindResource("HairlineDarkBrush") as Brush ?? FallbackHairlineDark;
        _hairlineLight = TryFindResource("HairlineLightBrush") as Brush ?? FallbackHairlineLight;

        SourceInitialized += OnSourceInitialized;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.BeginInvoke(PositionWindow);

        _leaveCheck.Tick += (_, _) => CheckLeave();
        _tick = new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Background, (_, _) => OnTick(), Dispatcher);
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
        Left = (SystemParameters.PrimaryScreenWidth - Width) / 2;
        Top = 0;
        UpdateRegion(force: true);
    }

    public void ApplySettings(AppSettings settings)
    {
        _settings = settings;
        Machine.DoNotDisturb = settings.DoNotDisturb;
        bool light = settings.LightGlass;
        Foreground = new SolidColorBrush(light ? Color.FromRgb(0x14, 0x16, 0x1C) : Color.FromRgb(0xF5, 0xF7, 0xFF));
        // Windows'un akrilik bulanıklığı pencere bölgesini yok sayıp tüm pencereyi kare boyuyor; bu yüzden kullanılmıyor.
        // Cam efekti açıksa yarı saydam dolgu (arkası soluk görünür), kapalıysa neredeyse opak.
        var fill = new SolidColorBrush(settings.Acrylic
            ? (light ? Color.FromArgb(0xD0, 0xF4, 0xF6, 0xFA) : Color.FromArgb(0xD8, 0x0E, 0x0F, 0x14))
            : (light ? Color.FromArgb(0xF2, 0xF4, 0xF6, 0xFA) : Color.FromArgb(0xF5, 0x0E, 0x0F, 0x14)));
        ShapeFill.Fill = fill;
        HairlineFill.Fill = light ? _hairlineLight : _hairlineDark;
        ApplyRims();
        if (_hwnd != IntPtr.Zero) Refresh();
    }

    void ApplyRims()
    {
        ShapeRim.Stroke = _rimAccent switch
        {
            RimAccent.Orange => _settings.LightGlass ? _waitingRimLight : _waitingRimDark,
            RimAccent.Green => _settings.LightGlass ? ResetRimLight : ResetRimDark,
            _ => _normalRimBrush,
        };
    }

    // ---------- Durum güncelleme ----------

    /// <summary>Servisler durum makinesini değiştirdikten sonra çağırır.</summary>
    public void Refresh()
    {
        var now = DateTime.UtcNow;
        var v = Machine.Current(now);
        // İçeri çekilmiş görünüm: fare üstünde değilse ince çizgi olarak çiz, üstüne gelince asıl görünüm açılır.
        if (v.Tucked && !_hovered) v = v with { Kind = IslandViewKind.Idle, Secondary = null };
        bool kindChanged = v.Kind != _view.Kind;
        _view = v;

        ApplyView(v, now, kindChanged);
        var (w, h) = v.Kind == IslandViewKind.LimitAlert
            ? (340.0, 40.0)
            : IslandLayout.SizeFor(v.Kind, _hovered);
        double b = IslandLayout.BubbleWidthFor(v.Secondary);
        SetTarget(w, h, b);
    }

    void OnTick()
    {
        // Süresi dolan ses/pil/yapay zeka görünümleri için yeniden değerlendir.
        Refresh();
        if (++_tickCount % 5 == 0) CheckFullscreen();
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
        RimAccent mainAccent = RimAccent.Normal;
        switch (v.Kind)
        {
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
                if (waiting) mainAccent = RimAccent.Orange;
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

            case IslandViewKind.LimitAlert:
                if (v.LimitAlert is { } alert)
                {
                    bool isLow = alert.Kind == LimitAlertKind.Low;
                    LimitAlertIcon.Text = isLow ? "\uE7BA" : "\uE72C";
                    LimitAlertIcon.Foreground = isLow
                        ? (_settings.LightGlass ? AlertLowLightBrush : WaitingBrush)
                        : (_settings.LightGlass ? AlertResetLightBrush : DoneBrush);
                    LimitAlertText.Text = alert.Message;
                    LimitAlertPanel.ToolTip = alert.Message + " · Kapatmak için tıkla";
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
        if (v.Kind != IslandViewKind.Media) SetEqualizer(false);
        Island.Cursor = (mainWaiting || v.Kind == IslandViewKind.LimitAlert) ? Cursors.Hand : null;

        bool bubbleWaiting = ApplySecondary(v.Secondary, true);
        RimAccent effectiveRim = mainAccent != RimAccent.Normal
            ? mainAccent
            : bubbleWaiting ? RimAccent.Orange : RimAccent.Normal;
        if (effectiveRim != _rimAccent)
        {
            _rimAccent = effectiveRim;
            ApplyRims();
        }

        if (panel != _shownPanel || kindChanged) ShowPanel(panel);
    }

    bool ApplySecondary(IslandSecondary? secondary, bool visible)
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
            BubbleMedia.Visibility = Visibility.Visible;
            Bubble.Cursor = Cursors.Hand;
            Bubble.ToolTip = string.IsNullOrWhiteSpace(media.Title) ? "Oynat / Duraklat" : media.Title;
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
        Artwork = image;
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

        _targetW = w;
        _targetH = h;
        _targetB = b;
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
        if (done)
        {
            _curW = _targetW;
            _curH = _targetH;
            _curB = _targetB;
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
        // Küçülürken üst kenara yapışır: boşta, kenar çubuğunun kapalı sekmesi gibi ekrandan çıkan koyu cam bir sekme.
        double top = TopMargin * Math.Clamp((_curH - 6.0) / 10.0, 0.0, 1.0);
        var layout = Metaball.ComputeLayout(
            Width, top, _curW, _curH, MaxRadius,
            _curB, IslandLayout.BubbleSize, IslandLayout.BubbleGap);
        var geo = Metaball.BuildGeometry(layout);
        _currentGeometry = geo;

        ShapeFill.Data = geo;
        ShapeSheen.Data = geo;
        ShapeRim.Data = geo;
        // 2 px çizgiyi şekle kırpmak tam 1 px iç kenar ışığı verir (pencere bölgesi tarafından kesilmez).
        ShapeRim.Clip = geo;
        HairlineFill.Data = geo;

        // Boşta da cam katmanları kullanılır (beyaz çizgi yerine koyu cam sekme).
        double hairlineT = 0.0;
        double glassT = 1.0;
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

        UpdateRegion();
    }

    void UpdateRegion(bool force = false)
    {
        if (_hwnd == IntPtr.Zero || _currentGeometry == null) return;
        var target = PresentationSource.FromVisual(this)?.CompositionTarget;
        double scaleX = target?.TransformToDevice.M11 ?? 1.0;
        double scaleY = target?.TransformToDevice.M22 ?? 1.0;

        var key = (_curW, _curH, _curB, scaleX, scaleY);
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

    // Büyürken ada yer değiştirir (yanındaki baloncuk kalkar, ada ortalanır) ve pencere bölgesi fareyi bir an dışarıda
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
        if (!_hovered || Island.IsMouseOver || Bubble.IsMouseOver) { _leaveCheck.Stop(); _outsideSince = null; return; }
        if (CursorInHoverZone()) { _outsideSince = null; return; }
        var now = DateTime.UtcNow;
        _outsideSince ??= now;
        if (now - _outsideSince.Value < TimeSpan.FromMilliseconds(120)) return;
        _leaveCheck.Stop();
        _outsideSince = null;
        _hovered = false;
        Refresh();
    }
        // Fare adadan yanındaki baloncuğa geçerken ada küçülmesin.
        if (_targetB > 0) zone.Union(new Rect(Canvas.GetLeft(Bubble), Canvas.GetTop(Bubble), Bubble.Width, Bubble.Height));

    bool CursorInHoverZone()
    {
        if (_hwnd == IntPtr.Zero || !GetCursorPos(out var p)) return false;
        var cursor = PointFromScreen(new Point(p.X, p.Y));
        var current = new Rect(Canvas.GetLeft(Island), Canvas.GetTop(Island), Island.Width, Island.Height);
        double top = TopMargin * Math.Clamp((_targetH - 6.0) / 10.0, 0.0, 1.0);
        var target = Metaball.ComputeLayout(Width, top, _targetW, _targetH, MaxRadius,
            _targetB, IslandLayout.BubbleSize, IslandLayout.BubbleGap);
        var zone = Rect.Union(current, new Rect(target.PillX, target.PillY, target.PillWidth, target.PillHeight));
        zone.Inflate(6, 6);
        return zone.Contains(cursor);
    }

    [StructLayout(LayoutKind.Sequential)] struct CursorPoint { public int X, Y; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out CursorPoint p);

    void Island_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (IsInsideButton(e.OriginalSource as DependencyObject)) return;
        if (_view.Kind == IslandViewKind.LimitAlert)
        {
            Machine.DismissLimitAlert(DateTime.UtcNow);
            Refresh();
            e.Handled = true;
            return;
        }
        if (_view.Kind == IslandViewKind.Ai && _view.Ai is { } ai)
        {
            // Müzik öndeyse yapay zeka baloncuğu yer değiştirir; yoksa o kaynağın penceresini açar.
            if (_view.Kind == IslandViewKind.Media) { Machine.BringAiToFront(DateTime.UtcNow); Refresh(); }
            else AiActivated?.Invoke(ai);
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
            Machine.BringMediaToFront(DateTime.UtcNow);
            Refresh();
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
