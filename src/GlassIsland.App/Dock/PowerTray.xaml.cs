using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Button = System.Windows.Controls.Button;
using UserControl = System.Windows.Controls.UserControl;

namespace GlassIsland.App.Dock;

internal partial class PowerTray : UserControl
{
    const int DurationSeconds = 5;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    readonly Stopwatch _elapsed = new();
    PowerAction? _pending;
    bool _chosen;

    internal event Action<PowerAction>? Chosen;

    public PowerTray()
    {
        InitializeComponent();
        AddChoice(LockTile, PowerAction.Lock);
        AddChoice(SleepTile, PowerAction.Sleep);
        AddChoice(HibernateTile, PowerAction.Hibernate);
        AddChoice(SignOutTile, PowerAction.SignOut);
        AddChoice(RestartTile, PowerAction.Restart);
        AddChoice(ShutdownTile, PowerAction.ShutDown);
        _timer.Tick += Tick;
        Unloaded += (_, _) => Reset();
    }

    void AddChoice(Button tile, PowerAction action)
    {
        try
        {
            if (PowerActions.Available(action))
            {
                tile.Click += (_, _) => SelectAction(action);
                return;
            }
        }
        catch (Win32Exception) { /* Destek bilgisi alınamadı. */ }
        Choices.Children.Remove(tile);
    }

    void SelectAction(PowerAction action)
    {
        if (!IsLoaded || _chosen || _pending != null) return;
        if (action is PowerAction.Lock or PowerAction.Sleep or PowerAction.Hibernate)
        {
            Choose(action);
            return;
        }

        (Heading.Text, Confirm.Content) = action switch
        {
            PowerAction.ShutDown => ("Bilgisayar kapanıyor", "Şimdi kapat"),
            PowerAction.Restart => ("Yeniden başlatılıyor", "Şimdi yeniden başlat"),
            _ => ("Oturum kapatılıyor", "Şimdi çık")
        };
        Ring.Stroke = new SolidColorBrush(action == PowerAction.ShutDown
            ? Color.FromRgb(0xE5, 0x66, 0x5C) : Color.FromRgb(0x54, 0x98, 0xEA));
        _pending = action;
        DrawRing(DurationSeconds);
        _elapsed.Restart();
        _timer.Start();
        ShowCountdown(true);
        Cancel.Focus();
    }

    void Tick(object? sender, EventArgs e)
    {
        if (_pending == null || !IsLoaded) return;
        double remaining = DurationSeconds - _elapsed.Elapsed.TotalSeconds;
        if (remaining <= 0) Finish();
        else DrawRing(remaining);
    }

    void DrawRing(double remaining)
    {
        Seconds.Text = ((int)Math.Ceiling(remaining)).ToString();
        // Tam çemberde yayın uçları çakışmasın.
        double angle = Math.Min(remaining / DurationSeconds, .99999) * Math.Tau;
        Arc.IsLargeArc = angle > Math.PI;
        Arc.Point = new Point(26 + 24.5 * Math.Sin(angle), 26 - 24.5 * Math.Cos(angle));
    }

    void CancelClick(object sender, RoutedEventArgs e) => Back();
    void ConfirmClick(object sender, RoutedEventArgs e) => Finish();

    void Finish()
    {
        if (_pending is { } action && IsLoaded) Choose(action);
    }

    void Choose(PowerAction action)
    {
        StopCountdown();
        _chosen = true;
        Chosen?.Invoke(action);
    }

    void StopCountdown()
    {
        _timer.Stop();
        _elapsed.Reset();
        _pending = null;
    }

    internal void Reset()
    {
        StopCountdown();
        _chosen = false;
        ShowCountdown(false, false);
    }

    internal bool Back()
    {
        if (_pending == null) return false;
        StopCountdown();
        ShowCountdown(false);
        FocusFirst();
        return true;
    }

    internal void FocusFirst()
    {
        if (_pending == null) LockTile.Focus();
        else Cancel.Focus();
    }

    void ShowCountdown(bool show, bool animate = true)
    {
        SetPage(Choices, !show);
        SetPage(Countdown, show);

        void SetPage(UIElement page, bool active)
        {
            page.IsEnabled = page.IsHitTestVisible = active;
            double from = page.Opacity;
            page.Opacity = active ? 1 : 0;
            page.BeginAnimation(OpacityProperty, animate
                ? new DoubleAnimation(from, active ? 1 : 0, TimeSpan.FromMilliseconds(150))
                    { FillBehavior = FillBehavior.Stop }
                : null);
        }
    }
}
