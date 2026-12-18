using System;
using System.Runtime.InteropServices;

namespace GlassIsland.App.Services;

/// <summary>
/// Windows'un kendi "Rahatsız etmeyin" modu. Resmi API yok; Windows ayarlarının kullandığı QuietHours COM
/// nesnesiyle seçili profili okur/değiştirir ("Unrestricted" = kapalı, "PriorityOnly" = açık).
/// Başarısız olursa null/false döner; hızlı ayarlar o zaman yalnızca GlassIsland'ın sessiz modunu kullanır.
/// </summary>
internal static class WindowsFocusAssist
{
    const string Off = "Microsoft.QuietHoursProfile.Unrestricted";
    const string On = "Microsoft.QuietHoursProfile.PriorityOnly";

    /// <summary>Windows Rahatsız Etmeyin açık mı; okunamazsa null.</summary>
    public static bool? TryGetEnabled()
    {
        try
        {
            if (Create().get_UserSelectedProfile(out var id) != 0 || string.IsNullOrEmpty(id)) return null;
            return !string.Equals(id, Off, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is COMException or InvalidCastException or ArgumentException) { return null; }
    }

    /// <summary>Windows Rahatsız Etmeyin modunu açar/kapatır; başarılıysa true.</summary>
    public static bool TrySetEnabled(bool enabled)
    {
        try { return Create().put_UserSelectedProfile(enabled ? On : Off) == 0; }
        catch (Exception e) when (e is COMException or InvalidCastException or ArgumentException) { return false; }
    }

    static IQuietHoursSettings Create() => (IQuietHoursSettings)Activator.CreateInstance(
        Type.GetTypeFromCLSID(new Guid("f53321fa-34f8-4b7f-b9a3-361877cb94cf"), throwOnError: true)!)!;

    [ComImport, Guid("6bff4732-81ec-4ffb-ae67-b6c1bc29631f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IQuietHoursSettings
    {
        [PreserveSig] int get_UserSelectedProfile([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int put_UserSelectedProfile([MarshalAs(UnmanagedType.LPWStr)] string id);
    }
}
