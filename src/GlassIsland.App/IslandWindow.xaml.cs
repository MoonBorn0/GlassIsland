using System;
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

    public IslandStateMachine Machine { get; } = new();

    public event Action? PlayPauseRequested;
    public event Action? NextRequested;
    public event Action? PreviousRequested;
    /// <summary>Kullanıcı adadaki yapay zeka durumuna tıkladı (ör. Claude penceresini öne getirmek için).</summary>
    public event Action<AiStatus>? AiActivated;

    AppSettings _settings;
    IntPtr _hwnd;
    double _curW = 120, _curH = 32, _targetW = 120, _targetH = 32;
    double _curB, _targetB;
    bool _animating, _hovered, _hiddenForFullscreen, _mainWaiting, _bubbleWaiting;
    TimeSpan _lastFrame;
    IslandView _view = new(IslandViewKind.Idle);
    FrameworkElement? _shownPanel;
    readonly Brush? _normalRimBrush;
    readonly Brush _waitingRimDark;
    readonly Brush _waitingRimLight;
    readonly DispatcherTimer _tick;
    int _tickCount;

    public IslandWindow(AppSettings settings)
    {
        _settings = settings;
        InitializeComponent();
        _normalRimBrush = Rim.BorderBrush;
        _waitingRimDark = TryFindResource("WaitingRimBrush") as Brush ?? WaitingBrush;
        _waitingRimLight = TryFindResource("WaitingRimBrushLight") as Brush ?? WaitingBrush;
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
        UpdateRegion();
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
        Fill.Background = fill;
        BubbleFill.Background = fill;
        ApplyRims();
    }

    void ApplyRims()
    {
        var waitingRim = _settings.LightGlass ? _waitingRimLight : _waitingRimDark;
        Rim.BorderBrush = _mainWaiting ? waitingRim : _normalRimBrush;
        BubbleRim.BorderBrush = _bubbleWaiting ? waitingRim : _normalRimBrush;
    }

    // ---------- Durum güncelleme ----------

    /// <summary>Servisler durum makinesini değiştirdikten sonra çağırır.</summary>
    public void Refresh()
    {
        var v = Machine.Current(DateTime.UtcNow);
        bool kindChanged = v.Kind != _view.Kind;
        _view = v;
        ApplyView(v, kindChanged);
        var (w, h) = IslandLayout.SizeFor(v.Kind, _hovered);
        double b = v.Secondary != null && !_hovered ? IslandLayout.BubbleSize : 0;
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

    void ApplyView(IslandView v, bool kindChanged)
    {
        FrameworkElement? panel = null;
        bool mainWaiting = false;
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
                AiText.Text = !string.IsNullOrWhiteSpace(ai.Text) ? ai.Text : ai.State switch
                {
                    AiState.Running => $"{ai.Source} çalışıyor",
                    AiState.Waiting => $"{ai.Source} onay bekliyor",
                    AiState.Done => $"{ai.Source} bitti",
                    _ => $"{ai.Source}: hata",
                };
                AiTokens.Text = ai.Tokens is long t ? TokenFormatter.Format(t) + " token" : "";
                var ago = DateTime.UtcNow - ai.UpdatedAt;
                AiDetails.Text = $"Kaynak: {ai.Source} · Son güncelleme: {(ago.TotalSeconds < 60 ? $"{Math.Max(0, (int)ago.TotalSeconds)} sn" : $"{(int)ago.TotalMinutes} dk")} önce"
                                 + (ai.Tokens is long tt ? $" · Toplam {tt:N0} token" : "")
                                 + (waiting ? " · Tıkla: pencereye git" : "");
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

        bool bubbleWaiting = ApplySecondary(v.Secondary, !_hovered);
        if (mainWaiting != _mainWaiting || bubbleWaiting != _bubbleWaiting)
        {
            _mainWaiting = mainWaiting;
            _bubbleWaiting = bubbleWaiting;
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
        foreach (var p in new FrameworkElement[] { MediaCompact, MediaExpanded, AiPanel, LevelPanel, BatteryPanel })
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

    // ---------- Boyut animasyonu ve pencere bölgesi ----------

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
        double gap = IslandLayout.BubbleGap * (_curB / IslandLayout.BubbleSize);
        double totalW = _curW + gap + _curB;
        double pillX = (Width - totalW) / 2;

        Canvas.SetLeft(Island, pillX);
        Canvas.SetTop(Island, TopMargin);
        Island.Width = _curW;
        Island.Height = _curH;
        var radius = new CornerRadius(Math.Min(_curH / 2, MaxRadius));
        Fill.CornerRadius = radius;
        Sheen.CornerRadius = radius;
        Rim.CornerRadius = radius;

        if (_curB >= 1)
        {
            double bubbleX = pillX + _curW + gap;
            double bubbleY = TopMargin + (IslandLayout.BubbleSize - _curB) / 2;
            Canvas.SetLeft(Bubble, bubbleX);
            Canvas.SetTop(Bubble, bubbleY);
            Bubble.Width = _curB;
            Bubble.Height = _curB;
            var bRadius = new CornerRadius(_curB / 2);
            BubbleFill.CornerRadius = bRadius;
            BubbleSheen.CornerRadius = bRadius;
            BubbleRim.CornerRadius = bRadius;
            BubbleBody.Opacity = Math.Clamp((_curB - 12) / 20.0, 0, 1);
            Bubble.Visibility = Visibility.Visible;
        }
        else
        {
            Bubble.Visibility = Visibility.Collapsed;
        }

        UpdateRegion();
    }

    void UpdateRegion()
    {
        if (_hwnd == IntPtr.Zero) return;
        double scale = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        double gap = IslandLayout.BubbleGap * (_curB / IslandLayout.BubbleSize);
        double totalW = _curW + gap + _curB;
        double pillX = (Width - totalW) / 2;

        int px = (int)Math.Round(pillX * scale);
        int py = (int)Math.Round(TopMargin * scale);
        int pw = (int)Math.Round(_curW * scale);
        int ph = (int)Math.Round(_curH * scale);
        int r = (int)Math.Round(Math.Min(_curH / 2, MaxRadius) * scale);

        if (_curB >= 1)
        {
            double bubbleX = pillX + _curW + gap;
            double bubbleY = TopMargin + (IslandLayout.BubbleSize - _curB) / 2;
            int bx = (int)Math.Round(bubbleX * scale);
            int by = (int)Math.Round(bubbleY * scale);
            int bSize = (int)Math.Round(_curB * scale);
            if (bSize >= 2)
            {
                Glass.SetPillWithBubbleRegion(_hwnd, px, py, pw, ph, r, bx, by, bSize);
                return;
            }
        }

        Glass.SetRoundRegion(_hwnd, px, py, pw, ph, r);
    }

    // ---------- Fare ----------

    void Island_MouseEnter(object sender, MouseEventArgs e) { _hovered = true; Refresh(); }
    void Island_MouseLeave(object sender, MouseEventArgs e) { _hovered = false; Refresh(); }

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
