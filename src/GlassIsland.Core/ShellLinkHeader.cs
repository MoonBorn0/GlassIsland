namespace GlassIsland.Core;

/// <summary>Kabuk bağlantısı (.lnk) başlığı: LinkFlags 20. bayttadır.</summary>
public static class ShellLinkHeader
{
    const int FlagsOffset = 20;
    const uint RunAsUser = 0x2000;

    /// <summary>Bağlantıda "Yönetici olarak çalıştır" işaretli mi?</summary>
    public static bool RunsAsAdmin(byte[] data, int start) =>
        start >= 0 && start + FlagsOffset + 4 <= data.Length &&
        (BitConverter.ToUInt32(data, start + FlagsOffset) & RunAsUser) != 0;
}
