using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using GlassIsland.Core;
using Windows.Networking.Connectivity;

namespace GlassIsland.App.Services;

/// <param name="LocationBlocked">Windows konum izni kapalı: çevredeki ağlar taranamaz, Networks yalnızca bağlı ve kayıtlı ağlardır.</param>
internal sealed record WifiSnapshot(bool LocationBlocked, IReadOnlyList<WifiNetwork> Networks);

internal enum WifiConnectResult { Connected, WrongPassword, Failed }

/// <summary>Windows'un Wi-Fi arabirimi (wlanapi). Hiçbir üye hata fırlatmaz; iş arka planda yapılır.</summary>
internal static class WifiService
{
    const int AccessDenied = 5;

    /// <param name="scan">Çevreyi yeniden taramayı da iste (sonuç birkaç saniye sonraki okumada görünür).</param>
    internal static Task<WifiSnapshot> ReadAsync(bool scan) => Task.Run(() => With(new WifiSnapshot(false, []), (handle, id) =>
    {
        if (scan) WlanScan(handle, ref id, 0, 0, 0);
        int result = WlanGetAvailableNetworkList(handle, ref id, 0, 0, out var list);
        if (result == 0)
        {
            try { return new WifiSnapshot(false, WifiNetworks.Merge(Rows<AVAILABLE_NETWORK>(list).Select(Describe))); }
            finally { WlanFreeMemory(list); }
        }
        return new WifiSnapshot(result == AccessDenied, WifiNetworks.Saved(Profiles(handle, id), Current()));
    }));

    /// <summary>Bağlı ağ; konum izni gerektirmez.</summary>
    internal static Task<WifiNetwork?> CurrentAsync() => Task.Run(Current);

    static WifiNetwork? Current()
    {
        try
        {
            foreach (var profile in NetworkInformation.GetConnectionProfiles())
                if (profile.IsWlanConnectionProfile && profile.GetNetworkConnectivityLevel() != NetworkConnectivityLevel.None)
                {
                    var ssid = profile.WlanConnectionProfileDetails.GetConnectedSsid();
                    return new(ssid.Length > 0 ? ssid : profile.ProfileName, profile.ProfileName, profile.GetSignalBars() * 20, WifiSecurity.Password, true);
                }
        }
        catch (Exception) { /* WinRT: bağlantı bu arada kopmuş olabilir */ }
        return null;
    }

    static WifiNetwork Describe(AVAILABLE_NETWORK n)
    {
        var (security, auth) = WifiNetworks.Describe(n.Secured, n.Auth);
        return new(Encoding.UTF8.GetString(n.Ssid.Bytes, 0, (int)Math.Min(n.Ssid.Length, 32)), n.Profile.Length > 0 ? n.Profile : null,
            n.Signal, security, (n.Flags & 1) != 0, auth);
    }

    /// <param name="password">Kayıtlı ya da açık ağda null. Kayıtlı ağda verilirse kayıtlı şifrenin yerini alır.</param>
    internal static Task<WifiConnectResult> ConnectAsync(WifiNetwork network, string? password) => Task.Run(() =>
    {
        if (password != null && !WifiNetworks.ValidPassword(password)) return WifiConnectResult.WrongPassword;
        return With(WifiConnectResult.Failed, (handle, id) =>
        {
            if (network.Profile is { } saved && password == null) return Connect(handle, id, saved);
            if (network.Security == WifiSecurity.Enterprise || network.Security == WifiSecurity.Password && password == null)
                return WifiConnectResult.Failed;

            var name = network.Profile ?? network.Ssid;
            string? old = null;
            if (network.Profile != null)
            {
                // Eski profil (şifresi şifrelenmiş halde) saklanır; okunamıyorsa üstüne yazma.
                if (WlanGetProfile(handle, ref id, name, 0, out var text, 0, 0) != 0) return WifiConnectResult.Failed;
                old = Marshal.PtrToStringUni(text);
                WlanFreeMemory(text);
            }
            var xml = old == null ? WifiNetworks.ProfileXml(network.Ssid, password, network.Auth) : WifiNetworks.WithPassword(old, password!);
            if (!Save(handle, id, xml)) return WifiConnectResult.Failed;
            var result = WifiConnectResult.Failed;
            try { return result = Connect(handle, id, name); }
            finally
            {
                if (result != WifiConnectResult.Connected)
                {
                    if (old != null) Save(handle, id, old);
                    else WlanDeleteProfile(handle, ref id, name, 0);
                }
            }
        });
    });

    /// <summary>Önce tüm kullanıcılar için, izin yoksa yalnızca bu kullanıcı için kaydeder.</summary>
    static bool Save(nint handle, Guid id, string xml) =>
        WlanSetProfile(handle, ref id, 0, xml, null, true, 0, out _) == 0 || WlanSetProfile(handle, ref id, 2, xml, null, true, 0, out _) == 0;

    static WifiConnectResult Connect(nint handle, Guid id, string profile)
    {
        var done = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        NotificationCallback callback = (data, _) =>
        {
            var note = Marshal.PtrToStructure<NOTIFICATION>(data);
            // 10: bağlanma bitti (neden 0 ise başarılı), 11: deneme başarısız.
            if (note.Source != 8 || note.Code is not (10 or 11) || note.Data == 0) return;
            var about = Marshal.PtrToStructure<CONNECTION_NOTIFICATION>(note.Data);
            if (about.Profile == profile && (note.Code == 10 || about.Reason != 0)) done.TrySetResult(about.Reason);
        };
        if (WlanRegisterNotification(handle, 8, false, callback, 0, 0, out _) != 0) return WifiConnectResult.Failed;
        try
        {
            var request = new CONNECTION_PARAMETERS { Profile = profile, BssType = 1 };
            if (WlanConnect(handle, ref id, ref request, 0) != 0) return WifiConnectResult.Failed;
            if (!done.Task.Wait(TimeSpan.FromSeconds(20))) return Current()?.Profile == profile ? WifiConnectResult.Connected : WifiConnectResult.Failed;
            return done.Task.Result == 0 ? WifiConnectResult.Connected
                : WifiNetworks.IsPasswordError(done.Task.Result) ? WifiConnectResult.WrongPassword : WifiConnectResult.Failed;
        }
        finally
        {
            WlanRegisterNotification(handle, 0, false, null, 0, 0, out _); // süren çağrı bitene kadar bekler
            GC.KeepAlive(callback);
        }
    }

    internal static Task<bool> DisconnectAsync() => Task.Run(() => With(false, (handle, id) => WlanDisconnect(handle, ref id, 0) == 0));

    /// <summary>Windows'un konum izni sorusunu gösterir (UI iş parçacığından çağrılır); izin yine yoksa false.</summary>
    internal static async Task<bool> RequestLocationAsync()
    {
        try { return await Windows.Devices.WiFi.WiFiAdapter.RequestAccessAsync() == Windows.Devices.WiFi.WiFiAccessStatus.Allowed; }
        catch (Exception) { return false; }
    }

    /// <summary>İlk Wi-Fi bağdaştırıcısıyla çalıştırır; bağdaştırıcı yoksa ya da hata olursa <paramref name="fallback"/>.</summary>
    static T With<T>(T fallback, Func<nint, Guid, T> run)
    {
        nint handle = 0, list = 0;
        try
        {
            if (WlanOpenHandle(2, 0, out _, out handle) != 0 || WlanEnumInterfaces(handle, 0, out list) != 0) return fallback;
            // WLAN_INTERFACE_INFO_LIST: sayı, dizin, sonra GUID ile başlayan kayıtlar.
            return Marshal.ReadInt32(list) > 0 ? run(handle, Marshal.PtrToStructure<Guid>(list + 8)) : fallback;
        }
        catch (Exception) { return fallback; }
        finally
        {
            if (list != 0) WlanFreeMemory(list);
            if (handle != 0) WlanCloseHandle(handle, 0);
        }
    }

    static string[] Profiles(nint handle, Guid id)
    {
        if (WlanGetProfileList(handle, ref id, 0, out var list) != 0) return [];
        try { return Rows<PROFILE_INFO>(list).Select(p => p.Name).ToArray(); }
        finally { WlanFreeMemory(list); }
    }

    static T[] Rows<T>(nint list) where T : struct
    {
        var rows = new T[Marshal.ReadInt32(list)];
        for (int i = 0; i < rows.Length; i++) rows[i] = Marshal.PtrToStructure<T>(list + 8 + i * Marshal.SizeOf<T>());
        return rows;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct PROFILE_INFO { [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Name; public uint Flags; }

    [StructLayout(LayoutKind.Sequential)]
    struct SSID { public uint Length; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] Bytes; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct AVAILABLE_NETWORK
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Profile;
        public SSID Ssid;
        public int BssType, BssCount, Connectable, NotConnectableReason, PhyCount;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)] public int[] Phys;
        public int MorePhys, Signal;
        [MarshalAs(UnmanagedType.Bool)] public bool Secured;
        public int Auth, Cipher, Flags, Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct NOTIFICATION { public int Source, Code; public Guid Interface; public int Size; public nint Data; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct CONNECTION_NOTIFICATION
    {
        public int Mode;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Profile;
        public SSID Ssid;
        public int BssType, Secured, Reason;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct CONNECTION_PARAMETERS { public int Mode; [MarshalAs(UnmanagedType.LPWStr)] public string Profile; public nint Ssid, Bssids; public int BssType, Flags; }

    delegate void NotificationCallback(nint data, nint context);

    [DllImport("wlanapi.dll")] static extern int WlanOpenHandle(int version, nint reserved, out int negotiated, out nint handle);
    [DllImport("wlanapi.dll")] static extern int WlanCloseHandle(nint handle, nint reserved);
    [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(nint memory);
    [DllImport("wlanapi.dll")] static extern int WlanEnumInterfaces(nint handle, nint reserved, out nint list);
    [DllImport("wlanapi.dll")] static extern int WlanScan(nint handle, ref Guid id, nint ssid, nint data, nint reserved);
    [DllImport("wlanapi.dll")] static extern int WlanGetAvailableNetworkList(nint handle, ref Guid id, int flags, nint reserved, out nint list);
    [DllImport("wlanapi.dll")] static extern int WlanGetProfileList(nint handle, ref Guid id, nint reserved, out nint list);
    [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] static extern int WlanGetProfile(nint handle, ref Guid id, string name, nint reserved, out nint xml, nint flags, nint access);
    [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] static extern int WlanSetProfile(nint handle, ref Guid id, int flags, string xml, string? security, bool overwrite, nint reserved, out int reason);
    [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] static extern int WlanDeleteProfile(nint handle, ref Guid id, string name, nint reserved);
    [DllImport("wlanapi.dll")] static extern int WlanConnect(nint handle, ref Guid id, ref CONNECTION_PARAMETERS parameters, nint reserved);
    [DllImport("wlanapi.dll")] static extern int WlanDisconnect(nint handle, ref Guid id, nint reserved);
    [DllImport("wlanapi.dll")] static extern int WlanRegisterNotification(nint handle, int source, bool ignoreDuplicate, NotificationCallback? callback, nint context, nint reserved, out int previous);
}
