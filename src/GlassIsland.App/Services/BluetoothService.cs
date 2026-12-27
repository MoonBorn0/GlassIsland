using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using GlassIsland.Core;
using Windows.Devices.Enumeration;

namespace GlassIsland.App.Services;

/// <summary>Eşleşmiş bir Bluetooth aygıtı bağlanınca adını ve pilini kısa süre gösterir.</summary>
internal sealed class BluetoothService(IslandWindow window) : IDisposable
{
    const string Connected = "System.Devices.Aep.IsConnected", Address = "System.Devices.Aep.DeviceAddress", Category = "System.Devices.Aep.Category";
    const string InstanceId = "System.Devices.DeviceInstanceId", Battery = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
    // Klasik Bluetooth ve Bluetooth LE.
    const string Paired = "(System.Devices.Aep.ProtocolId:=\"{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}\" OR " +
        "System.Devices.Aep.ProtocolId:=\"{bb7bb05e-5972-42b5-94fc-76eaa7084d49}\") AND " +
        "System.Devices.Aep.IsPaired:=System.StructuredQueryType.Boolean#True";

    // İzleyici olayları iş parçacığı havuzundan gelir.
    readonly object _gate = new();
    readonly BluetoothTracker _tracker = new();
    readonly Dictionary<string, DeviceInformation> _devices = new();
    DeviceWatcher? _watcher;
    Timer? _batteryTimer;
    bool _disposed;

    public void Start()
    {
        try
        {
            _batteryTimer = new Timer(_ => _ = ScanBattery(), null, TimeSpan.FromMinutes(1), Timeout.InfiniteTimeSpan);
            _watcher = DeviceInformation.CreateWatcher(Paired, new[] { Connected, Address, Category }, DeviceInformationKind.AssociationEndpoint);
            _watcher.Added += (_, device) =>
            {
                lock (_gate) _devices[device.Id] = device;
                Update(device);
            };
            _watcher.Updated += (_, change) =>
            {
                DeviceInformation? device;
                lock (_gate)
                {
                    if (!_devices.TryGetValue(change.Id, out device)) return;
                    device.Update(change);
                }
                Update(device);
            };
            _watcher.Removed += (_, change) => { lock (_gate) _devices.Remove(change.Id); };
            _watcher.EnumerationCompleted += (_, _) => { lock (_gate) _tracker.ListCompleted(); };
            _watcher.Start();
        }
        catch (Exception e) when (e is COMException or InvalidOperationException) { _watcher = null; /* Bluetooth yok */ }
    }

    async void Update(DeviceInformation device)
    {
        try
        {
            lock (_gate)
                if (!_tracker.Update(device.Id, device.Properties.GetValueOrDefault(Connected) is true, DateTime.UtcNow)) return;
            // Pil düzeyi bağlantıdan biraz sonra gelir; hemen okunursa önceki bağlantınınki görünür.
            await Task.Delay(2000);
            if (device.Properties.GetValueOrDefault(Connected) is not true) return;
            var category = device.Properties.GetValueOrDefault(Category) is string[] { Length: > 0 } all ? all[0] : "";
            var address = device.Properties.GetValueOrDefault(Address) as string ?? "";
            var battery = await ReadBattery(address);
            bool low;
            lock (_gate)
            {
                if (_disposed) return;
                low = _tracker.BatteryLow(device.Id, battery);
            }
            var card = new ConnectedDevice(device.Name, category, battery, low);
            _ = window.Dispatcher.BeginInvoke(() =>
            {
                lock (_gate) if (_disposed) return;
                window.Machine.ShowDevice(card, DateTime.UtcNow);
                window.Refresh();
            });
        }
        catch (Exception) { /* WinRT: aygıt bu arada kaldırılmış olabilir; kart çıkmaz */ }
    }

    async Task ScanBattery()
    {
        try
        {
            List<(string Id, string Name, string Category, string Address)> connected;
            lock (_gate)
            {
                if (_disposed) return;
                connected = _devices.Values
                    .Where(d => d.Properties.GetValueOrDefault(Connected) is true)
                    .Select(d => (d.Id, d.Name,
                        d.Properties.GetValueOrDefault(Category) is string[] { Length: > 0 } all ? all[0] : "",
                        d.Properties.GetValueOrDefault(Address) as string ?? ""))
                    .ToList();
            }
            foreach (var device in connected)
            {
                var battery = await ReadBattery(device.Address);
                bool low;
                lock (_gate)
                {
                    if (_disposed) return;
                    low = _tracker.BatteryLow(device.Id, battery);
                }
                if (!low) continue;
                var card = new ConnectedDevice(device.Name, device.Category, battery, true);
                _ = window.Dispatcher.BeginInvoke(() =>
                {
                    lock (_gate) if (_disposed) return;
                    window.Machine.ShowDevice(card, DateTime.UtcNow);
                    window.Refresh();
                });
            }
        }
        catch (Exception) { /* Bluetooth aygıtı tarama sırasında kaybolabilir. */ }
        finally
        {
            lock (_gate)
                if (!_disposed) _batteryTimer?.Change(TimeSpan.FromMinutes(5), Timeout.InfiniteTimeSpan);
        }
    }

    internal static async Task<int?> ReadBattery(string address)
    {
        var nodes = await DeviceInformation.FindAllAsync(InstanceId + ":~<\"BTH\"", new[] { InstanceId, Battery }, DeviceInformationKind.Device);
        foreach (var node in nodes)
            if (node.Properties.GetValueOrDefault(Battery) is byte level and <= 100 &&
                node.Properties.GetValueOrDefault(InstanceId) is string id && BluetoothTracker.IsSameDevice(id, address)) return level;
        return null;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _batteryTimer?.Dispose();
            _batteryTimer = null;
        }
        try { _watcher?.Stop(); }
        catch (InvalidOperationException) { }
    }
}
