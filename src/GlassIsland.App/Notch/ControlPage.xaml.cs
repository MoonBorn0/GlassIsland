using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GlassIsland.App.Services;
using GlassIsland.Core;
using Windows.Devices.Radios;
using Button = System.Windows.Controls.Button;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using UserControl = System.Windows.Controls.UserControl;

namespace GlassIsland.App.Notch;

/// <summary>Kontrol merkezi: parlaklık, ses, Wi-Fi, Bluetooth, Rahatsız Etmeyin, ekran alıntısı, kilit ve güç.</summary>
internal partial class ControlPage : UserControl, INotchPage
{
    static readonly SolidColorBrush DarkGlyph = Frozen(0xFF, 0x14, 0x16, 0x1C);

    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    readonly LevelSender _brightness = new(SystemControls.SetBrightness), _volume = new(SystemControls.SetVolume);
    bool _active, _dnd, _radioBusy;

    public event Action<bool>? DoNotDisturbRequested;
    public event Action? SnipRequested;

    public ControlPage()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => Refresh();
    }

    public bool Active
    {
        get => _active;
        set
        {
            if (_active == value) return;
            _active = value;
            _timer.IsEnabled = value;
            if (value) Refresh();
            else ShowPowerChoices(false);
        }
    }

    async void Refresh()
    {
        SetDnd(WindowsFocusAssist.TryGetEnabled() ?? _dnd);
        var volume = await Task.Run(SystemControls.GetVolume);
        if (!Volume.IsMouseCaptured && !_volume.Busy) SetLevel(Volume, volume);
        if (!_radioBusy)
        {
            SetTile(Wifi, WifiState, await SystemControls.GetRadioAsync(RadioKind.WiFi));
            SetTile(Bluetooth, BluetoothState, await SystemControls.GetRadioAsync(RadioKind.Bluetooth));
        }
        var brightness = await Task.Run(SystemControls.GetBrightness);
        if (!Brightness.IsMouseCaptured && !_brightness.Busy) SetLevel(Brightness, brightness);
    }

    // ---------- Sürgüler ----------

    void SetLevel(Border track, int? level)
    {
        track.IsEnabled = level != null;
        track.Opacity = level != null ? 1 : 0.4;
        bool volume = track == Volume;
        (volume ? VolumeFill : BrightnessFill).Height = track.Height * (level ?? 0) / 100;
        // Simge dolgunun üstünde kalınca koyu, altındaki boş zeminde pencere renginde.
        var glyph = volume ? VolumeGlyph : BrightnessGlyph;
        if (level >= 18) glyph.Foreground = DarkGlyph;
        else glyph.ClearValue(TextBlock.ForegroundProperty);
        if (volume) VolumeGlyph.Text = level == 0 ? "\uE74F" : "\uE767";
    }

    void Slider_Down(object sender, MouseButtonEventArgs e)
    {
        ((Border)sender).CaptureMouse();
        Drag((Border)sender, e);
        e.Handled = true;
    }

    void Slider_Move(object sender, MouseEventArgs e)
    {
        if (((Border)sender).IsMouseCaptured) Drag((Border)sender, e);
    }

    void Slider_Up(object sender, MouseButtonEventArgs e)
    {
        ((Border)sender).ReleaseMouseCapture();
        e.Handled = true;
    }

    void Drag(Border track, MouseEventArgs e)
    {
        int level = (int)Math.Round(Math.Clamp(1 - e.GetPosition(track).Y / track.Height, 0, 1) * 100);
        SetLevel(track, level);
        (track == Volume ? _volume : _brightness).Send(level);
    }

    /// <summary>Sürüklerken gelen değerleri sırayla, arka planda ve yalnızca en sonuncusunu göndererek uygular.</summary>
    sealed class LevelSender(Action<int> apply)
    {
        int? _next;
        public bool Busy { get; private set; }

        public async void Send(int level)
        {
            _next = level;
            if (Busy) return;
            Busy = true;
            while (_next is { } value)
            {
                _next = null;
                await Task.Run(() => apply(value));
            }
            Busy = false;
        }
    }

    // ---------- Kutucuklar ----------

    static void SetTile(Button tile, TextBlock state, bool? on)
    {
        tile.IsEnabled = on != null;
        state.Text = on switch { true => Lang.T("Açık"), false => Lang.T("Kapalı"), _ => Lang.T("Yok") };
        if (on == true)
        {
            tile.SetResourceReference(BackgroundProperty, "AccentFillBrush");
            tile.Foreground = Brushes.White;
        }
        else
        {
            tile.ClearValue(BackgroundProperty);
            tile.ClearValue(ForegroundProperty);
        }
    }

    void SetDnd(bool on)
    {
        _dnd = on;
        SetTile(Dnd, DndState, on);
    }

    void Dnd_Click(object sender, RoutedEventArgs e)
    {
        SetDnd(!_dnd);
        DoNotDisturbRequested?.Invoke(_dnd);
    }

    void Wifi_Click(object sender, RoutedEventArgs e) => ToggleRadio(RadioKind.WiFi, "ms-settings:network-wifi");
    void Bluetooth_Click(object sender, RoutedEventArgs e) => ToggleRadio(RadioKind.Bluetooth, "ms-settings:bluetooth");

    async void ToggleRadio(RadioKind kind, string settingsPage)
    {
        if (_radioBusy) return;
        _radioBusy = true;
        bool done = await SystemControls.GetRadioAsync(kind) is { } on && await SystemControls.SetRadioAsync(kind, !on);
        _radioBusy = false;
        if (!done) Open(settingsPage);
        Refresh();
    }

    void Clip_Click(object sender, RoutedEventArgs e) => SnipRequested?.Invoke();
    void Lock_Click(object sender, RoutedEventArgs e) => SystemControls.LockWorkStation();

    static void Open(string uri)
    {
        try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true })?.Dispose(); }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException) { }
    }

    // ---------- Güç ----------

    void ShowPowerChoices(bool show)
    {
        PowerChoices.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        Tiles.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
    }

    void Power_Click(object sender, RoutedEventArgs e) => ShowPowerChoices(true);
    void CancelPower_Click(object sender, RoutedEventArgs e) => ShowPowerChoices(false);

    void Sleep_Click(object sender, RoutedEventArgs e)
    {
        ShowPowerChoices(false);
        System.Windows.Forms.Application.SetSuspendState(System.Windows.Forms.PowerState.Suspend, false, false);
    }

    void Restart_Click(object sender, RoutedEventArgs e) => Shutdown("/r /t 0");
    void Shutdown_Click(object sender, RoutedEventArgs e) => Shutdown("/s /t 0");

    static void Shutdown(string arguments)
    {
        try
        {
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), arguments)
                { CreateNoWindow = true, UseShellExecute = false })?.Dispose();
        }
        catch (Win32Exception) { }
    }

    static SolidColorBrush Frozen(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }
}
