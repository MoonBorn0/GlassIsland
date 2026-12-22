using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using GlassIsland.App.Services;
using GlassIsland.Core;
using Windows.Devices.Radios;

namespace GlassIsland.App.Dock;

/// <summary>Wi-Fi: aç/kapat, ağ listesi, şifreyle bağlanma, bağlantıyı kesme.</summary>
internal sealed class QuickWifi : QuickSection
{
    readonly RadioSwitch _radio;
    readonly StackPanel _top = new(), _rows = new();
    WifiSnapshot? _shown;
    WifiNetwork? _asking;
    PasswordBox? _password;
    string? _connecting, _failed, _message;

    internal QuickWifi(QuickLook look) : base(look, "\uE701", "Wi-Fi", 6)
    {
        _radio = new RadioSwitch(this, RadioKind.WiFi, "Wi-Fi aç/kapat");
        Body.Children.Add(_top);
        Body.Children.Add(new ScrollViewer { MaxHeight = 236, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _rows });
    }

    protected override void OnExpanded(bool expanded)
    {
        _asking = null;
        _password = null;
        _failed = _message = null;
        _shown = null;
        _rows.Children.Clear();
        _top.Children.Clear();
        if (expanded) _top.Children.Add(Note(_radio.On == false ? "Wi-Fi kapalı." : "Ağlar aranıyor…"));
    }

    protected override async Task ReadAsync()
    {
        if (!await _radio.ReadAsync()) return;
        if (_radio.On != true)
        {
            SetState(_radio.On == null ? "Yok" : "Kapalı");
            if (Expanded) OnExpanded(true);
            return;
        }
        if (_connecting != null) return;
        var current = await WifiService.CurrentAsync();
        if (!Alive || _connecting != null) return;
        SetState(current?.Ssid ?? "Bağlı değil");
        if (!Expanded || _asking != null) return; // şifre yazılırken liste oynamasın
        var next = await WifiService.ReadAsync(scan: true);
        if (!Alive || !Expanded || _asking != null || _connecting != null) return;
        if (_shown != null && _shown.LocationBlocked == next.LocationBlocked && _shown.Networks.SequenceEqual(next.Networks)) return;
        _shown = next;
        Render();
    }

    void Render()
    {
        _top.Children.Clear();
        _rows.Children.Clear();
        if (_shown is not { } shown) return;
        if (shown.LocationBlocked)
        {
            _top.Children.Add(Note("Çevredeki ağları görmek için Windows konum izni gerekiyor. Kapalıyken yalnızca kayıtlı ağlar listelenir."));
            var allow = Small("Konum iznini aç", AllowLocation);
            allow.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
            allow.Margin = new Thickness(6, 4, 0, 4);
            _top.Children.Add(allow);
        }
        else if (shown.Networks.Count == 0) _top.Children.Add(Note("Ağ bulunamadı."));
        foreach (var network in shown.Networks)
        {
            bool busy = _connecting == network.Ssid;
            var detail = busy ? "Bağlanıyor…" : network.Ssid == _failed ? _message : network.Connected ? "Bağlı" : network.Profile != null && network.Signal != null ? "Kayıtlı" : null;
            UIElement? right = network.Connected && !busy ? Small("Bağlantıyı kes", Disconnect)
                : network.Security != WifiSecurity.Open && network.Signal != null ? Icon("\uE72E", 12) : null;
            var row = Item(Bars(network.Signal), network.Ssid, detail, right, () => Choose(network));
            row.IsEnabled = _connecting == null;
            _rows.Children.Add(row);
            if (_asking == network) _rows.Children.Add(PasswordForm(network));
        }
    }

    static string? Bars(int? signal) => signal switch { null => null, > 75 => "\uE701", > 50 => "\uE874", > 25 => "\uE873", _ => "\uE872" };

    void Choose(WifiNetwork network)
    {
        if (network.Connected || _connecting != null) return;
        _password = null;
        _failed = _message = null;
        if (_asking == network) { _asking = null; Render(); return; }
        _asking = null;
        if (network.Profile != null || network.Security == WifiSecurity.Open) { Connect(network, null); return; }
        if (network.Security == WifiSecurity.Enterprise)
        {
            (_failed, _message) = (network.Ssid, "Bu kurumsal ağa ilk bağlantı Windows Ayarları'ndan yapılmalı.");
            Render();
            return;
        }
        Ask(network);
    }

    void Ask(WifiNetwork network)
    {
        _asking = network;
        _password = new PasswordBox { Padding = new Thickness(8, 6, 8, 6), VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 64,
            Background = System.Windows.Media.Brushes.Transparent, Foreground = Look.Ink, CaretBrush = Look.Ink };
        AutomationProperties.SetName(_password, network.Ssid + " şifresi");
        Render();
        // Dock odak almaz, panelin penceresi de kendiliğinden etkinleşmez; klavye için öne alınır.
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (_password == null || PresentationSource.FromVisual(_password) is not HwndSource window) return;
            SetForegroundWindow(window.Handle);
            Keyboard.Focus(_password);
        });
    }

    DockPanel PasswordForm(WifiNetwork network)
    {
        var box = _password!;
        void Submit() { if (box.Password.Length > 0) Connect(network, box.Password); }
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Submit(); } };
        var form = Line(null, box, Small("Bağlan", Submit));
        form.Margin = new Thickness(10, 5, 0, 5);
        return form;
    }

    async void Connect(WifiNetwork network, string? password)
    {
        (_connecting, _asking, _password, _failed, _message) = (network.Ssid, null, null, null, null);
        SetState("Bağlanıyor…");
        Render();
        var result = await WifiService.ConnectAsync(network, password);
        _connecting = null;
        if (!Alive) return;
        if (result != WifiConnectResult.Connected)
        {
            _failed = network.Ssid;
            _message = result == WifiConnectResult.WrongPassword ? "Şifre yanlış" : network.Signal == null ? "Bağlanılamadı; ağ yakında olmayabilir." : "Bağlanılamadı";
            if (Expanded)
                if (result == WifiConnectResult.WrongPassword && network.Security == WifiSecurity.Password) Ask(network);
                else Render();
        }
        else _shown = null;
        Update();
    }

    async void Disconnect()
    {
        if (_connecting != null) return;
        await WifiService.DisconnectAsync();
        _shown = null;
        Update();
    }

    async void AllowLocation()
    {
        if (await WifiService.RequestLocationAsync()) { Update(); return; }
        // Bu izin yalnızca Windows'un kendi sayfasından açılabilir.
        try { Process.Start(new ProcessStartInfo("ms-settings:privacy-location") { UseShellExecute = true })?.Dispose(); }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException) { }
        ClosePanel();
    }

    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint window);
}
