using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GlassIsland.App.Services;

/// <summary>Şarj kablosu takılınca / çıkarılınca pil yüzdesini kısa süre gösterir.</summary>
internal sealed class BatteryService : IDisposable
{
    readonly IslandWindow _window;
    bool? _lastCharging;

    public BatteryService(IslandWindow window) => _window = window;

    public void Start()
    {
        var status = SystemInformation.PowerStatus;
        if (status.BatteryChargeStatus.HasFlag(BatteryChargeStatus.NoSystemBattery)) return;
        _lastCharging = status.PowerLineStatus == PowerLineStatus.Online;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
    }

    void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.StatusChange) return;
        _window.Dispatcher.BeginInvoke(() =>
        {
            var status = SystemInformation.PowerStatus;
            bool charging = status.PowerLineStatus == PowerLineStatus.Online;
            if (charging == _lastCharging) return;
            _lastCharging = charging;
            _window.Machine.ShowBattery((int)Math.Round(status.BatteryLifePercent * 100), charging, DateTime.UtcNow);
            _window.Refresh();
        });
    }

    public void Dispose() => SystemEvents.PowerModeChanged -= OnPowerModeChanged;
}
