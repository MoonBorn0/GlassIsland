using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GlassIsland.App.Services;
using GlassIsland.Core;
using NAudio.CoreAudioApi;

namespace GlassIsland.App.Dock;

internal partial class DockFlyout : Popup
{
    /// <summary>Güncel uygulama ayarlarını verir (App.Services / App.xaml.cs tarafından bağlanır).</summary>
    internal static Func<AppSettings>? GetSettings;

    /// <summary>Hızlı ayarlar panelinden ayar değiştirildiğinde tetiklenir (App.xaml.cs içinde Apply'a bağlanır).</summary>
    internal static event Action<AppSettings>? SettingsChanged;

    bool _refreshing;

    public DockFlyout() => InitializeComponent();

    internal static void Show(Button target, bool light, Func<DockStatus>? readStatus = null)
    {
        var panel = new DockFlyout { PlacementTarget = target, HorizontalOffset = (target.ActualWidth - 324) / 2 };
        LightDismiss.Attach(panel);
        if (light)
        {
            panel.Card.Background = Brushes.WhiteSmoke;
            panel.Title.Foreground = Brushes.Black;
        }
        if (readStatus == null)
        {
            panel.Dates.Visibility = Visibility.Visible;
            panel.Title.Text = DateTime.Today.ToString("d MMMM yyyy dddd", CultureInfo.GetCultureInfo("tr-TR"));
            panel.Month.SelectedDate = DateTime.Today;
            panel.Dates.Children.Insert(1, new NotificationPanel(light, (Style)panel.Resources["Action"]));
        }
        else
        {
            panel.Quick.Visibility = Visibility.Visible;
            panel.Title.Text = "Hızlı ayarlar";
            // Windows'un kendi Rahatsız Etmeyin durumu esas; Windows'ta değiştirildiyse adanın sessiz modu da ona uysun.
            var current = GetSettings?.Invoke();
            bool dnd = WindowsFocusAssist.TryGetEnabled() ?? current?.DoNotDisturb ?? false;
            panel.SetDndVisual(dnd);
            if (current != null && current.DoNotDisturb != dnd)
            {
                current.DoNotDisturb = dnd;
                SettingsChanged?.Invoke(current);
            }
            if (panel.TrayIcons.Bind())
            {
                panel.TraySection.Visibility = Visibility.Visible;
                panel.TrayIcons.Invoked += () => panel.IsOpen = false;
            }
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (_, _) => panel.Refresh(readStatus());
            panel.Closed += (_, _) => timer.Stop();
            panel.Refresh(readStatus());
            timer.Start();
        }
        panel.IsOpen = true;
    }

    void Refresh(DockStatus status)
    {
        Network.Content = !status.NetworkUp ? "Ağ bağlantısı yok" : status.Wifi ? "Wi-Fi bağlı" : "Ağ bağlı";
        Power.Content = status.BatteryPercent is int level
            ? $"Pil %{level}" + (status.Charging ? " · Fişte" : "")
            : "Güç ve uyku";
        if (!Volume.IsMouseCaptureWithin)
            WithAudio(device => UpdateAudio(device));
    }

    void UpdateAudio(MMDevice device)
    {
        var audio = device.AudioEndpointVolume;
        var percent = (int)Math.Round(audio.MasterVolumeLevelScalar * 100);
        Mute.Content = audio.Mute ? "Sesi aç" : "Sessize al";
        Level.Text = $"%{percent}";
        _refreshing = true;
        try { Volume.Value = percent; }
        finally { _refreshing = false; }
    }

    void WithAudio(Action<MMDevice> apply)
    {
        try
        {
            using var devices = new MMDeviceEnumerator();
            using var device = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            apply(device);
            Volume.IsEnabled = Mute.IsEnabled = true;
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or UnauthorizedAccessException)
        {
            Volume.IsEnabled = Mute.IsEnabled = false;
            Level.Text = "—";
            Mute.Content = "Ses yok";
        }
    }

    void ToggleDnd(object sender, RoutedEventArgs e)
    {
        bool next = Dnd.IsChecked == true;
        SetDndVisual(next);
        SetDoNotDisturb(next);
    }

    /// <summary>Windows'un ve adanın Rahatsız Etmeyin modunu birlikte değiştirir.</summary>
    internal static void SetDoNotDisturb(bool next)
    {
        WindowsFocusAssist.TrySetEnabled(next);
        if (GetSettings?.Invoke() is { } settings)
        {
            settings.DoNotDisturb = next;
            SettingsChanged?.Invoke(settings);
        }
    }

    void SetDndVisual(bool active)
    {
        Dnd.IsChecked = active;
        DndState.Text = active ? "Açık" : "Kapalı";
        DndState.Opacity = active ? 0.95 : 0.65;
    }

    void ToggleMute(object sender, RoutedEventArgs e) => WithAudio(device =>
    {
        var audio = device.AudioEndpointVolume;
        audio.Mute = !audio.Mute;
        UpdateAudio(device);
    });

    void ChangeVolume(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_refreshing || !IsOpen) return;
        WithAudio(device =>
        {
            var audio = device.AudioEndpointVolume;
            audio.MasterVolumeLevelScalar = (float)(e.NewValue / 100);
            if (audio.Mute && e.NewValue > 0) audio.Mute = false;
            UpdateAudio(device);
        });
    }

    void OpenSettings(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:" + ((Button)sender).Tag) { UseShellExecute = true });
            IsOpen = false;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            Error.Text = "Windows ayarları açılamadı.";
        }
    }

    void OnKeyDownCard(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) IsOpen = false;
    }
}
