using System;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;
using Windows.Devices.Radios;

namespace GlassIsland.App.Notch;

/// <summary>Kontrol merkezi sayfasının Windows tarafı: ses, parlaklık, Wi-Fi ve Bluetooth. Desteklenmeyen null döner.</summary>
internal static class SystemControls
{
    /// <summary>Ses düzeyi (0-100); sessizdeyse 0.</summary>
    internal static int? GetVolume()
    {
        try
        {
            using var devices = new MMDeviceEnumerator();
            using var device = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            var audio = device.AudioEndpointVolume;
            return audio.Mute ? 0 : (int)Math.Round(audio.MasterVolumeLevelScalar * 100);
        }
        catch (Exception e) when (e is COMException or InvalidOperationException or UnauthorizedAccessException) { return null; }
    }

    internal static void SetVolume(int value)
    {
        try
        {
            using var devices = new MMDeviceEnumerator();
            using var device = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            var audio = device.AudioEndpointVolume;
            audio.MasterVolumeLevelScalar = value / 100f;
            if (audio.Mute && value > 0) audio.Mute = false;
        }
        catch (Exception e) when (e is COMException or InvalidOperationException or UnauthorizedAccessException) { }
    }

    internal static void ToggleMute()
    {
        try
        {
            using var devices = new MMDeviceEnumerator();
            using var device = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            var audio = device.AudioEndpointVolume;
            audio.Mute = !audio.Mute;
        }
        catch (Exception e) when (e is COMException or InvalidOperationException or UnauthorizedAccessException) { }
    }

    /// <summary>Dizüstü ekranının parlaklığı (0-100). WMI yavaştır; arka planda çağır.</summary>
    internal static int? GetBrightness()
    {
        try
        {
            using var search = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness");
            using var found = search.Get();
            foreach (var item in found)
                using (item) return Convert.ToInt32(item["CurrentBrightness"]);
        }
        catch (Exception e) when (e is ManagementException or UnauthorizedAccessException or COMException) { }
        return null;
    }

    internal static void SetBrightness(int value)
    {
        try
        {
            using var search = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods");
            using var found = search.Get();
            foreach (ManagementObject item in found)
                using (item) item.InvokeMethod("WmiSetBrightness", new object[] { 1, (byte)value });
        }
        catch (Exception e) when (e is ManagementException or UnauthorizedAccessException or COMException) { }
    }

    /// <summary>Radyo açık mı; bilgisayarda yoksa ya da okunamazsa null.</summary>
    internal static async Task<bool?> GetRadioAsync(RadioKind kind)
    {
        try { return await FindAsync(kind) is { } radio ? radio.State == RadioState.On : null; }
        catch (Exception) { return null; /* WinRT: hizmet kapalı olabilir */ }
    }

    internal static async Task<bool> SetRadioAsync(RadioKind kind, bool enabled)
    {
        try
        {
            return await Radio.RequestAccessAsync() == RadioAccessStatus.Allowed
                   && await FindAsync(kind) is { } radio
                   && await radio.SetStateAsync(enabled ? RadioState.On : RadioState.Off) == RadioAccessStatus.Allowed;
        }
        catch (Exception) { return false; }
    }

    static async Task<Radio?> FindAsync(RadioKind kind)
    {
        foreach (var radio in await Radio.GetRadiosAsync())
            if (radio.Kind == kind) return radio;
        return null;
    }

    [DllImport("user32.dll")] internal static extern bool LockWorkStation();
}
