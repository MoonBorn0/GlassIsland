namespace GlassIsland.Core;

/// <summary>
/// Windows atlama listesi dosyalarının adı: uygulama kimliğinin (AppUserModelID, büyük harf, UTF-16)
/// CRC-64'ü, 16 onaltılık hane. Örn. "Microsoft.Windows.Explorer" → f01b4d95cf55d32a.
/// </summary>
public static class JumpListId
{
    const ulong Poly = 0x92C64265D32139A4;

    public static string FileName(string appId)
    {
        ulong crc = ulong.MaxValue;
        foreach (char ch in appId.ToUpperInvariant())
        {
            crc = Step(crc, (byte)ch);
            crc = Step(crc, (byte)(ch >> 8));
        }
        return crc.ToString("x16");
    }

    static ulong Step(ulong crc, byte b)
    {
        crc ^= b;
        for (int i = 0; i < 8; i++) crc = (crc & 1) != 0 ? (crc >> 1) ^ Poly : crc >> 1;
        return crc;
    }
}
