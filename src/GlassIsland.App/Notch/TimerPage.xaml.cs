using System;
using System.Globalization;
using System.Windows;
using GlassIsland.Core;
using UserControl = System.Windows.Controls.UserControl;

namespace GlassIsland.App.Notch;

/// <summary>Zamanlayıcı, pomodoro ve kronometre.</summary>
internal partial class TimerPage : UserControl
{
    public IslandTimer Timer { get; set; } = new();
    public event Action? Changed;

    public TimerPage() => InitializeComponent();

    public void Update(DateTime now)
    {
        bool on = Timer.Mode != TimerMode.Off;
        Running.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        Choices.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        if (!on) return;
        TimeText.Text = Timer.Display(now);
        ModeText.Text = (Timer.Paused ? Lang.T("Duraklatıldı · ") : "") + Timer.Mode switch
        {
            TimerMode.Focus => Lang.F("Pomodoro, {0}. tur", Timer.Round),
            TimerMode.Break => Lang.T("Mola"),
            TimerMode.Stopwatch => Lang.T("Kronometre"),
            _ => Lang.T("Zamanlayıcı"),
        };
        PauseButton.Content = Timer.Paused ? Lang.T("Devam et") : Lang.T("Duraklat");
        ExtendButton.Visibility = Timer.Mode == TimerMode.Stopwatch ? Visibility.Collapsed : Visibility.Visible;
    }

    void Preset_Click(object sender, RoutedEventArgs e) => Do(now => Timer.StartCountdown(
        TimeSpan.FromMinutes(int.Parse((string)((FrameworkElement)sender).Tag, CultureInfo.InvariantCulture)), now));
    void Pomodoro_Click(object sender, RoutedEventArgs e) => Do(Timer.StartPomodoro);
    void Stopwatch_Click(object sender, RoutedEventArgs e) => Do(Timer.StartStopwatch);
    void Pause_Click(object sender, RoutedEventArgs e) => Do(Timer.TogglePause);
    void Extend_Click(object sender, RoutedEventArgs e) => Do(_ => Timer.Extend(TimeSpan.FromMinutes(1)));
    void Stop_Click(object sender, RoutedEventArgs e) => Do(_ => Timer.Stop());

    void Do(Action<DateTime> action)
    {
        action(DateTime.UtcNow);
        Changed?.Invoke();
    }
}
