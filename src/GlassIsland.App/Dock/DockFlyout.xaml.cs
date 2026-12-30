using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GlassIsland.App.Native;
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

    static DockFlyout? _open;
    readonly Brush? _darkBg, _darkBorder;
    bool _refreshing, _audioBusy;
    Action<AudioEndpointVolume>? _audioChange;

    public DockFlyout()
    {
        InitializeComponent();
        _darkBg = Card.Background;
        _darkBorder = Card.BorderBrush;
    }

    internal static void ApplySettings(AppSettings settings)
    {
        if (_open is { IsOpen: true } open) open.ApplyTheme(settings);
    }

    void ApplyTheme(AppSettings settings)
    {
        if (settings.LightGlass)
        {
            Card.Background = Brushes.WhiteSmoke;
            Card.BorderBrush = _darkBorder;
            Title.Foreground = Brushes.Black;
        }
        else
        {
            Card.Background = GlassPaint.PanelFill(settings, GlassPaint.PopupAlpha(settings)) ?? _darkBg;
            Card.BorderBrush = GlassPaint.Rim(settings) ?? _darkBorder;
            Title.Foreground = Brushes.White;
        }
    }

    internal static void Show(Button target, bool light, Func<DockStatus>? readStatus = null)
    {
        // Açık panelin düğmesine yeniden basmak kapatır.
        if (_open is { IsOpen: true } open)
        {
            open.IsOpen = false;
            if (open.PlacementTarget == target) return;
        }
        var panel = _open = new DockFlyout { PlacementTarget = target, HorizontalOffset = (target.ActualWidth - 324) / 2 };
        LightDismiss.Attach(panel);
        var current = GetSettings?.Invoke();
        if (current != null) panel.ApplyTheme(current);
        else if (light)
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
            panel.AddSections(light, readStatus);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (_, _) => panel.Refresh(readStatus());
            panel.Closed += (_, _) => timer.Stop();
            panel.Refresh(readStatus());
            timer.Start();
        }
        panel.IsOpen = true;
    }

    /// <summary>Wi-Fi, Bluetooth, ses aygıtı ve güç bölümleri; aynı anda yalnızca biri açık durur.</summary>
    void AddSections(bool light, Func<DockStatus> readStatus)
    {
        // Açılan bölüm paneli büyütür; ekrana sığmayan kısım kaydırılır.
        var source = PresentationSource.FromVisual(PlacementTarget);
        if (source is System.Windows.Interop.HwndSource window)
            Card.MaxHeight = System.Windows.Forms.Screen.FromHandle(window.Handle).WorkingArea.Height / window.CompositionTarget.TransformToDevice.M22 - 90;
        var look = new QuickLook(light ? Brushes.Black : Brushes.White, (Style)Resources["Action"], (Style)Resources["Switch"]);
        var all = new QuickSection[] { new QuickWifi(look), new QuickBluetooth(look), new QuickSound(look), new QuickPower(look, readStatus) };
        foreach (var section in all)
        {
            Sections.Children.Add(section);
            section.Opening += () => { foreach (var other in all) if (other != section) other.Expanded = false; };
            section.CloseRequested += () => IsOpen = false;
            Opened += (_, _) => section.Start();
            Closed += (_, _) => section.Stop();
        }
    }

    void Refresh(DockStatus status)
    {
        if (!Volume.IsMouseCaptureWithin)
            WithAudio();
    }

    void ShowAudio((int Percent, bool Muted)? level)
    {
        Volume.IsEnabled = Mute.IsEnabled = level != null;
        if (level is not var (percent, muted))
        {
            Level.Text = "—";
            Mute.Content = "Ses yok";
            return;
        }
        Mute.Content = muted ? "Sesi aç" : "Sessize al";
        Level.Text = $"%{percent}";
        if (Volume.IsMouseCaptureWithin) return; // sürüklenen kaydırıcıyı geri çekme
        _refreshing = true;
        try { Volume.Value = percent; }
        finally { _refreshing = false; }
    }

    /// <summary>Sesi arka planda değiştirir ve okur: Windows'un ses hizmeti takılırsa panel donmaz. Beklerken gelen son değişiklik geçerlidir.</summary>
    async void WithAudio(Action<AudioEndpointVolume>? change = null)
    {
        if (change != null) _audioChange = change;
        if (_audioBusy) return;
        _audioBusy = true;
        do
        {
            var next = _audioChange;
            _audioChange = null;
            ShowAudio(await Task.Run(() => UseAudio(next)));
        } while (_audioChange != null);
        _audioBusy = false;
    }

    static (int Percent, bool Muted)? UseAudio(Action<AudioEndpointVolume>? change)
    {
        try
        {
            using var devices = new MMDeviceEnumerator();
            using var device = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            var audio = device.AudioEndpointVolume;
            change?.Invoke(audio);
            return ((int)Math.Round(audio.MasterVolumeLevelScalar * 100), audio.Mute);
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or InvalidCastException or UnauthorizedAccessException) { return null; }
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

    void ToggleTray(object sender, RoutedEventArgs e)
    {
        bool show = TrayIcons.Visibility != Visibility.Visible;
        TrayIcons.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        TrayChevron.Text = show ? "\uE70E" : "\uE70D";
    }

    void SetDndVisual(bool active)
    {
        Dnd.IsChecked = active;
        DndState.Text = active ? "Açık" : "Kapalı";
        DndState.Opacity = active ? 0.95 : 0.65;
    }

    void ToggleMute(object sender, RoutedEventArgs e) => WithAudio(audio => audio.Mute = !audio.Mute);

    void ChangeVolume(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_refreshing || !IsOpen) return;
        double value = e.NewValue;
        WithAudio(audio =>
        {
            audio.MasterVolumeLevelScalar = (float)(value / 100);
            if (audio.Mute && value > 0) audio.Mute = false;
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
