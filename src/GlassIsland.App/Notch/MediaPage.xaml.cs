using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GlassIsland.Core;
using UserControl = System.Windows.Controls.UserControl;

namespace GlassIsland.App.Notch;

internal readonly record struct MediaTimeline(TimeSpan Position, TimeSpan Duration);

/// <summary>Çentik panelindeki müzik sayfası: dönen plak, süre çizgisi ve oynatma düğmeleri.</summary>
internal partial class MediaPage : UserControl, INotchPage
{
    readonly DispatcherTimer _timelineTimer;
    Func<MediaTimeline?>? _readTimeline;
    bool _active;
    bool _hasMedia;
    bool _isPlaying;
    bool _spinning;
    TimeSpan _position;
    TimeSpan _duration;

    public bool Active
    {
        get => _active;
        set
        {
            if (_active == value) return;
            _active = value;
            SyncRuntimeState();
        }
    }

    public Func<MediaTimeline?>? ReadTimeline
    {
        get => _readTimeline;
        set
        {
            _readTimeline = value;
            if (value == null) HideTimeline();
            else if (_active && IsLoaded && _hasMedia) RefreshTimeline();
        }
    }

    public event Action? PlayPauseRequested, NextRequested, PreviousRequested;
    public event Action<TimeSpan>? SeekRequested;

    public MediaPage()
    {
        InitializeComponent();
        _timelineTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(500),
        };
        _timelineTimer.Tick += (_, _) =>
        {
            if (_active && _hasMedia) RefreshTimeline();
        };
        Loaded += (_, _) => SyncRuntimeState();
        Unloaded += (_, _) => StopRuntimeState();
    }

    public void Update(MediaInfo? media)
    {
        if (media == null)
        {
            _hasMedia = false;
            _isPlaying = false;
            PlayerGrid.Visibility = Visibility.Collapsed;
            EmptyText.Visibility = Visibility.Visible;
            HideTimeline();
            SetSpin(false);
            return;
        }

        bool wasEmpty = !_hasMedia;
        _hasMedia = true;
        _isPlaying = media.IsPlaying;

        EmptyText.Visibility = Visibility.Collapsed;
        PlayerGrid.Visibility = Visibility.Visible;

        string title = string.IsNullOrWhiteSpace(media.Title) ? Lang.T("Bilinmeyen parça") : media.Title;
        if (TitleText.Text != title) TitleText.Text = title;

        string artist = media.Artist ?? "";
        if (ArtistText.Text != artist) ArtistText.Text = artist;

        string glyph = media.IsPlaying ? "\uE769" : "\uE768";
        if (!Equals(PlayPauseButton.Content, glyph)) PlayPauseButton.Content = glyph;

        SetSpin(_active && IsLoaded && _isPlaying);
        if (wasEmpty && _active && IsLoaded) RefreshTimeline();
    }

    public void SetArtwork(BitmapSource? image)
    {
        if (image == null)
        {
            ArtEllipse.Fill = null;
            ArtFallbackIcon.Visibility = Visibility.Visible;
            return;
        }

        var brush = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
        if (brush.CanFreeze) brush.Freeze();
        ArtEllipse.Fill = brush;
        ArtFallbackIcon.Visibility = Visibility.Collapsed;
    }

    /// <summary>Şarkı sözü şeridini günceller; null ise gizler.</summary>
    public void SetLyric(string? current, string next)
    {
        if (current == null)
        {
            if (LyricStrip.Visibility != Visibility.Collapsed)
                LyricStrip.Visibility = Visibility.Collapsed;
            return;
        }
        if (LyricStrip.Visibility != Visibility.Visible)
            LyricStrip.Visibility = Visibility.Visible;
        if (CurrentLyric.Text != current) CurrentLyric.Text = current;
        if (NextLyric.Text != next) NextLyric.Text = next;
    }

    void SyncRuntimeState()
    {
        if (!_active || !IsLoaded)
        {
            StopRuntimeState();
            return;
        }

        if (!_timelineTimer.IsEnabled) _timelineTimer.Start();
        if (_hasMedia) RefreshTimeline();
        SetSpin(_hasMedia && _isPlaying);
    }

    void StopRuntimeState()
    {
        if (_timelineTimer.IsEnabled) _timelineTimer.Stop();
        SetSpin(false);
    }

    void SetSpin(bool on)
    {
        if (on == _spinning) return;
        _spinning = on;

        double angle = DiscRotate.Angle;
        if (double.IsNaN(angle) || double.IsInfinity(angle)) angle = 0;
        angle = ((angle % 360.0) + 360.0) % 360.0;

        if (on)
        {
            var anim = new DoubleAnimation(angle, angle + 360.0, TimeSpan.FromSeconds(8))
            {
                RepeatBehavior = RepeatBehavior.Forever,
            };
            Timeline.SetDesiredFrameRate(anim, 30); // ekran hızında çizmek boşuna işlemci harcar
            DiscRotate.BeginAnimation(RotateTransform.AngleProperty, anim);
        }
        else
        {
            // Duraklayınca olduğu açıda kalsın, animasyon saati tamamen dursun.
            DiscRotate.Angle = angle;
            DiscRotate.BeginAnimation(RotateTransform.AngleProperty, null);
        }
    }

    void RefreshTimeline()
    {
        var timeline = _readTimeline?.Invoke();
        if (timeline is not { } tl || tl.Duration <= TimeSpan.Zero)
        {
            HideTimeline();
            return;
        }

        var pos = tl.Position < TimeSpan.Zero
            ? TimeSpan.Zero
            : tl.Position > tl.Duration ? tl.Duration : tl.Position;
        ApplyTimeline(pos, tl.Duration);
    }

    void ApplyTimeline(TimeSpan position, TimeSpan duration)
    {
        _position = position;
        _duration = duration;

        if (TimelineRow.Visibility != Visibility.Visible)
            TimelineRow.Visibility = Visibility.Visible;

        string elapsed = FormatTime(position);
        if (ElapsedText.Text != elapsed) ElapsedText.Text = elapsed;

        var left = duration - position;
        if (left < TimeSpan.Zero) left = TimeSpan.Zero;
        string remaining = "-" + FormatTime(left);
        if (RemainingText.Text != remaining) RemainingText.Text = remaining;

        UpdateProgressVisual();
    }

    void HideTimeline()
    {
        _position = TimeSpan.Zero;
        _duration = TimeSpan.Zero;
        if (TimelineRow.Visibility != Visibility.Collapsed)
            TimelineRow.Visibility = Visibility.Collapsed;
    }

    void UpdateProgressVisual()
    {
        if (_duration <= TimeSpan.Zero) return;
        double trackWidth = SeekTrack.ActualWidth;
        if (trackWidth <= 0) return;

        double ratio = Math.Clamp((double)_position.Ticks / _duration.Ticks, 0.0, 1.0);
        double fillWidth = trackWidth * ratio;
        ProgressFill.Width = fillWidth;
        ThumbOffset.X = Math.Clamp(fillWidth - 4.5, 0.0, Math.Max(0.0, trackWidth - 9.0));
    }

    static string FormatTime(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        return t.TotalHours >= 1
            ? string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds)
            : string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}", (int)t.TotalMinutes, t.Seconds);
    }

    void SeekTrack_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_duration <= TimeSpan.Zero || SeekTrack.ActualWidth <= 0) return;
        double x = e.GetPosition(SeekTrack).X;
        double ratio = Math.Clamp(x / SeekTrack.ActualWidth, 0.0, 1.0);
        var target = TimeSpan.FromTicks((long)(_duration.Ticks * ratio));
        ApplyTimeline(target, _duration);
        SeekRequested?.Invoke(target);
        e.Handled = true;
    }

    void SeekTrack_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateProgressVisual();

    void PlayPause_Click(object sender, RoutedEventArgs e) => PlayPauseRequested?.Invoke();
    void Next_Click(object sender, RoutedEventArgs e) => NextRequested?.Invoke();
    void Previous_Click(object sender, RoutedEventArgs e) => PreviousRequested?.Invoke();
}
