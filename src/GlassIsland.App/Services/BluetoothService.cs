using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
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
    internal const string Paired = "(System.Devices.Aep.ProtocolId:=\"{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}\" OR " +
        "System.Devices.Aep.ProtocolId:=\"{bb7bb05e-5972-42b5-94fc-76eaa7084d49}\") AND " +
        "System.Devices.Aep.IsPaired:=System.StructuredQueryType.Boolean#True";

    // İzleyici olayları iş parçacığı havuzundan gelir.
    readonly object _gate = new();
    readonly BluetoothTracker _tracker = new();
    readonly Dictionary<string, DeviceInformation> _devices = new();
    DeviceWatcher? _watcher;

    public void Start()
    {
        try
        {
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
            var card = new ConnectedDevice(device.Name, category, await ReadBattery(device.Properties.GetValueOrDefault(Address) as string ?? ""));
            _ = window.Dispatcher.BeginInvoke(() => { window.Machine.ShowDevice(card, DateTime.UtcNow); window.Refresh(); });
        }
        catch (Exception) { /* WinRT: aygıt bu arada kaldırılmış olabilir; kart çıkmaz */ }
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
        try { _watcher?.Stop(); }
        catch (InvalidOperationException) { }
    }
}
