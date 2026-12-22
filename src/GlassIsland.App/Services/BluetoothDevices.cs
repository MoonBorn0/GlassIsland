using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

namespace GlassIsland.App.Services;

/// <param name="CanConnect">Windows bu aygıtı uygulamadan bağlayıp kesmeye izin veriyor (klasik Bluetooth ses aygıtları).</param>
internal sealed record BluetoothItem(string Id, string Name, string Category, bool Connected, bool CanConnect, int? Battery);

internal sealed record BluetoothCandidate(string Id, string Name, string Category);

/// <param name="Pin">Gösterilecek kod; aygıtta yazılacak ya da iki tarafta karşılaştırılacak.</param>
/// <param name="TypeOnDevice">true: kullanıcı kodu aygıtta yazmalı (klavye). false: kod iki tarafta aynı mı diye onaylamalı.</param>
internal sealed record PairingQuestion(string DeviceName, string Pin, bool TypeOnDevice);

/// <summary>Eşleşmiş Bluetooth aygıtları. Hiçbir üye hata fırlatmaz.</summary>
internal static class BluetoothDevices
{
    internal const string Connected = "System.Devices.Aep.IsConnected", Address = "System.Devices.Aep.DeviceAddress",
        Category = "System.Devices.Aep.Category", Container = "System.Devices.Aep.ContainerId";
    static readonly PropertyKey EndpointContainer = new(new Guid("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"), 2);

    internal static string CategoryOf(DeviceInformation device) =>
        device.Properties.GetValueOrDefault(Category) is string[] { Length: > 0 } all ? all[0] : "";

    /// <summary>Eşleşmiş aygıtlar: önce bağlı olanlar, sonra ada göre.</summary>
    internal static Task<IReadOnlyList<BluetoothItem>> ReadAsync() => Task.Run<IReadOnlyList<BluetoothItem>>(async () =>
    {
        try
        {
            var audio = AudioFilters();
            var found = new List<DeviceInformation>();
            // Windows'un hazır sorguları yeni aygıt aramadan, hemen döner (yalnızca IsPaired ile sormak ~30 sn sürüyor).
            foreach (var selector in new[] { BluetoothDevice.GetDeviceSelectorFromPairingState(true), BluetoothLEDevice.GetDeviceSelectorFromPairingState(true) })
                found.AddRange((await DeviceInformation.FindAllAsync(selector, new[] { Connected, Address, Category, Container }, DeviceInformationKind.AssociationEndpoint)).Where(d => d.Pairing.IsPaired));
            var items = new List<BluetoothItem>();
            // Hem klasik hem LE konuşan aygıt iki kayıtla gelir.
            foreach (var same in found.Where(d => d.Name.Length > 0).GroupBy(d => d.Properties.GetValueOrDefault(Container) as Guid? ?? Guid.NewGuid()))
            {
                bool connected = same.Any(d => d.Properties.GetValueOrDefault(Connected) is true);
                var device = same.First();
                int? battery = connected ? await BluetoothService.ReadBattery(device.Properties.GetValueOrDefault(Address) as string ?? "") : null;
                items.Add(new(device.Id, device.Name, CategoryOf(device), connected, audio.Any(a => a.Container == same.Key), battery));
            }
            return items.OrderByDescending(i => i.Connected).ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        }
        catch (Exception) { return []; /* WinRT: Bluetooth hizmeti kapalı olabilir */ }
    });

    /// <summary>Ses aygıtını bağlar/keser ve durum gerçekten değişene kadar (en çok ~12 sn) bekler.</summary>
    internal static Task<bool> SetConnectedAsync(BluetoothItem item, bool connected) => Task.Run(async () =>
    {
        try
        {
            var device = await DeviceInformation.CreateFromIdAsync(item.Id, new[] { Connected, Container }, DeviceInformationKind.AssociationEndpoint);
            if (device.Properties.GetValueOrDefault(Container) is not Guid container) return false;
            bool sent = false;
            foreach (var filter in AudioFilters().Where(f => f.Container == container)) sent |= Send(filter.Id, connected);
            for (int i = 0; sent && i < 24; i++)
            {
                await Task.Delay(500);
                device = await DeviceInformation.CreateFromIdAsync(item.Id, new[] { Connected }, DeviceInformationKind.AssociationEndpoint);
                if (device.Properties.GetValueOrDefault(Connected) is true == connected) return true;
            }
        }
        catch (Exception) { /* WinRT/COM: aygıt bu arada kaldırılmış olabilir */ }
        return false;
    });

    /// <summary>Bluetooth ses uçlarının sürücü filtreleri; bağlı olmayan aygıtınkiler de "Unplugged" olarak durur.</summary>
    static List<(string Id, Guid Container)> AudioFilters()
    {
        var filters = new List<(string, Guid)>();
        using var devices = new MMDeviceEnumerator();
        foreach (var device in devices.EnumerateAudioEndPoints(DataFlow.All, DeviceState.Active | DeviceState.Unplugged))
            using (device)
                try
                {
                    var id = device.DeviceTopology.GetConnector(0).ConnectedToDeviceId;
                    if (id.Contains(@"\\?\bth", StringComparison.OrdinalIgnoreCase) && device.Properties.Contains(EndpointContainer) &&
                        device.Properties[EndpointContainer].Value is Guid container) filters.Add((id, container));
                }
                catch (Exception e) when (e is COMException or InvalidOperationException or InvalidCastException) { }
        return filters;
    }

    static bool Send(string filterId, bool connect)
    {
        var devices = (IMMDeviceEnumerator)new DeviceEnumerator();
        try
        {
            var iid = typeof(IKsControl).GUID;
            if (devices.GetDevice(filterId, out var device) < 0 || device.Activate(ref iid, 23 /* CLSCTX_ALL */, 0, out var control) < 0) return false;
            // KSPROPSETID_BtAudio: 0 = ONESHOT_RECONNECT, 1 = ONESHOT_DISCONNECT; Flags 1 = KSPROPERTY_TYPE_GET.
            var property = new KSPROPERTY { Set = new("7FA06C40-B8F6-4C7E-8556-E8C33A12E54D"), Id = connect ? 0 : 1, Flags = 1 };
            return ((IKsControl)control).KsProperty(ref property, Marshal.SizeOf<KSPROPERTY>(), 0, 0, out _) >= 0;
        }
        finally { Marshal.ReleaseComObject(devices); }
    }

    [StructLayout(LayoutKind.Sequential)] struct KSPROPERTY { public Guid Set; public int Id, Flags; }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class DeviceEnumerator { }

    // Kullanılmayan yöntemler tablodaki sırayı korur.
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints();
        [PreserveSig] int GetDefaultAudioEndpoint();
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
    }

    [ComImport, Guid("28F54685-06FD-11D2-B27A-00A0C9223196"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IKsControl
    {
        [PreserveSig] int KsProperty(ref KSPROPERTY property, int length, nint data, int dataLength, out int returned);
    }
}

/// <summary>Eşleştirme modundaki yakın aygıtları arar. Dispose aramayı durdurur. Hata fırlatmaz.</summary>
internal sealed class BluetoothFinder : IDisposable
{
    readonly object _gate = new();
    readonly Dictionary<string, DeviceInformation> _found = new();
    readonly List<DeviceWatcher> _watchers = new();

    /// <summary>Bulunanların tam listesi her değiştiğinde (iş parçacığı havuzundan) gelir. Adsız aygıtlar listelenmez.</summary>
    internal event Action<IReadOnlyList<BluetoothCandidate>>? Changed;

    internal void Start()
    {
        foreach (var selector in new[] { BluetoothDevice.GetDeviceSelectorFromPairingState(false), BluetoothLEDevice.GetDeviceSelectorFromPairingState(false) })
            try
            {
                var watcher = DeviceInformation.CreateWatcher(selector, new[] { BluetoothDevices.Category }, DeviceInformationKind.AssociationEndpoint);
                watcher.Added += (_, device) => Update(() => _found[device.Id] = device);
                watcher.Updated += (_, change) => Update(() => { if (_found.TryGetValue(change.Id, out var device)) device.Update(change); });
                watcher.Removed += (_, change) => Update(() => _found.Remove(change.Id));
                watcher.Start();
                _watchers.Add(watcher);
            }
            catch (Exception) { /* WinRT: Bluetooth kapalı */ }
    }

    void Update(Action change)
    {
        BluetoothCandidate[] list;
        lock (_gate)
        {
            change();
            // Çift modlu aygıt aynı adla iki kez bulunur; klasik kayıt (kimliği "Bluetooth#") yeğlenir.
            list = _found.Values.Where(d => d.Name.Length > 0).OrderBy(d => d.Id.StartsWith("BluetoothLE", StringComparison.Ordinal))
                .DistinctBy(d => d.Name).OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(d => new BluetoothCandidate(d.Id, d.Name, BluetoothDevices.CategoryOf(d))).ToArray();
        }
        Changed?.Invoke(list);
    }

    /// <param name="confirm">Kod sorusu; iş parçacığı havuzundan çağrılır. TypeOnDevice ise dönüşü beklenmeden kabul edilir.</param>
    internal async Task<bool> PairAsync(BluetoothCandidate device, Func<PairingQuestion, Task<bool>> confirm)
    {
        try
        {
            var info = await DeviceInformation.CreateFromIdAsync(device.Id);
            var pairing = info.Pairing.Custom;
            pairing.PairingRequested += async (sender, request) =>
            {
                var deferral = request.GetDeferral();
                try
                {
                    var question = new PairingQuestion(device.Name, request.Pin, request.PairingKind == DevicePairingKinds.DisplayPin);
                    if (request.PairingKind == DevicePairingKinds.ConfirmOnly) request.Accept();
                    else if (question.TypeOnDevice) { _ = confirm(question); request.Accept(); }
                    else if (await confirm(question)) request.Accept();
                }
                catch (Exception) { /* istek zaman aşımına uğramış olabilir */ }
                finally { deferral.Complete(); }
            };
            var result = await pairing.PairAsync(DevicePairingKinds.ConfirmOnly | DevicePairingKinds.DisplayPin | DevicePairingKinds.ConfirmPinMatch);
            return result.Status is DevicePairingResultStatus.Paired or DevicePairingResultStatus.AlreadyPaired;
        }
        catch (Exception) { return false; }
    }

    public void Dispose()
    {
        Changed = null;
        foreach (var watcher in _watchers)
            try { watcher.Stop(); }
            catch (InvalidOperationException) { }
        _watchers.Clear();
    }
}
