using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using GlassIsland.App.Native;
using GlassIsland.Core;

namespace GlassIsland.App;

public partial class IslandWindow : Window
{
    const double TopMargin = 4;
    const double MaxRadius = 22;

    public IslandStateMachine Machine { get; } = new();

    public event Action? PlayPauseRequested;
    public event Action? NextRequested;
    public event Action? PreviousRequested;
    /// <summary>Kullanıcı adadaki yapay zeka durumuna tıkladı (ör. Claude penceresini öne getirmek için).</summary>
    public event Action<AiStatus>? AiActivated;

    AppSettings _settings;
    IntPtr _hwnd;
    double _curW = 120, _curH = 32, _targetW = 120, _targetH = 32;
    bool _animating, _hovered, _hiddenForFullscreen;
    TimeSpan _lastFrame;
    IslandView _view = new(IslandViewKind.Idle);
    FrameworkElement? _shownPanel;
    readonly DispatcherTimer _tick;
    int _tickCount;

    public IslandWindow(AppSettings settings)
    {
        _settings = settings;
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.BeginInvoke(PositionWindow);
        _tick = new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Background, (_, _) => OnTick(), Dispatcher);
    }

    void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        if (HwndSource.FromHwnd(_hwnd) is { } src) src.CompositionTarget.BackgroundColor = Colors.Transparent;
        Glass.PrepareWindow(_hwnd);
        PositionWindow();
        ApplySettings(_settings);
        UpdateRegion();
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
        // Akrilik açıksa hafif ton; kapalıysa neredeyse opak dolgu (arkada bulanıklık yok).
        Fill.Background = new SolidColorBrush(settings.Acrylic
            ? (light ? Color.FromArgb(0x80, 0xF4, 0xF6, 0xFA) : Color.FromArgb(0x90, 0x0E, 0x0F, 0x14))
            : (light ? Color.FromArgb(0xF2, 0xF4, 0xF6, 0xFA) : Color.FromArgb(0xF5, 0x0E, 0x0F, 0x14)));
        if (_hwnd != IntPtr.Zero)
            Glass.SetAcrylic(_hwnd, settings.Acrylic, light ? 0x30FFFFFFu : 0x40101018u);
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
        SetTarget(w, h);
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
                AiText.Text = !string.IsNullOrWhiteSpace(ai.Text) ? ai.Text : ai.State switch
                {
                    AiState.Running => $"{ai.Source} çalışıyor",
                    AiState.Done => $"{ai.Source} bitti",
                    _ => $"{ai.Source}: hata",
                };
                AiTokens.Text = ai.Tokens is long t ? TokenFormatter.Format(t) + " token" : "";
                var ago = DateTime.UtcNow - ai.UpdatedAt;
                AiDetails.Text = $"Kaynak: {ai.Source} · Son güncelleme: {(ago.TotalSeconds < 60 ? $"{Math.Max(0, (int)ago.TotalSeconds)} sn" : $"{(int)ago.TotalMinutes} dk")} önce"
                                 + (ai.Tokens is long tt ? $" · Toplam {tt:N0} token" : "");
                bool running = ai.State == AiState.Running;
                AiSpinner.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
                AiIcon.Visibility = running ? Visibility.Collapsed : Visibility.Visible;
                AiIcon.Text = ai.State == AiState.Done ? "\uE73E" : "\uE783";
                AiIcon.Foreground = new SolidColorBrush(ai.State == AiState.Done ? Color.FromRgb(0x6E, 0xE7, 0x9C) : Color.FromRgb(0xFF, 0x7A, 0x7A));
                SetSpinner(running);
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

        if (v.Kind != IslandViewKind.Ai) SetSpinner(false);
        if (v.Kind != IslandViewKind.Media) SetEqualizer(false);
        if (panel != _shownPanel || kindChanged) ShowPanel(panel);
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
    }

    // ---------- Küçük animasyonlar (yalnızca görünürken çalışır) ----------

    bool _spinning, _eqRunning;

    void SetSpinner(bool on)
    {
        if (on == _spinning) return;
        _spinning = on;
        SpinnerRotate.BeginAnimation(RotateTransform.AngleProperty,
            on ? new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1)) { RepeatBehavior = RepeatBehavior.Forever } : null);
    }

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

    void SetTarget(double w, double h)
    {
        if (w == _targetW && h == _targetH) return;
        _targetW = w; _targetH = h;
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
        bool done = Math.Abs(_targetW - _curW) < 0.5 && Math.Abs(_targetH - _curH) < 0.5;
        if (done) { _curW = _targetW; _curH = _targetH; }

        ApplySize();
        if (done)
        {
            CompositionTarget.Rendering -= OnRendering;
            _animating = false;
        }
    }

    void ApplySize()
    {
        Island.Width = _curW;
        Island.Height = _curH;
        var radius = new CornerRadius(Math.Min(_curH / 2, MaxRadius));
        Fill.CornerRadius = radius;
        Sheen.CornerRadius = radius;
        Rim.CornerRadius = radius;
        UpdateRegion();
    }

    void UpdateRegion()
    {
        if (_hwnd == IntPtr.Zero) return;
        double scale = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        double x = (Width - _curW) / 2;
        int r = (int)Math.Round(Math.Min(_curH / 2, MaxRadius) * scale);
        Glass.SetRoundRegion(_hwnd,
            (int)Math.Round(x * scale), (int)Math.Round(TopMargin * scale),
            (int)Math.Round(_curW * scale), (int)Math.Round(_curH * scale), r);
    }

    // ---------- Fare ----------

    void Island_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e) { _hovered = true; Refresh(); }
    void Island_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e) { _hovered = false; Refresh(); }

    void PlayPause_Click(object sender, RoutedEventArgs e) => PlayPauseRequested?.Invoke();
    void Next_Click(object sender, RoutedEventArgs e) => NextRequested?.Invoke();
    void Previous_Click(object sender, RoutedEventArgs e) => PreviousRequested?.Invoke();
}
