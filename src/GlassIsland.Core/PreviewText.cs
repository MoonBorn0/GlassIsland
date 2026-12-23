using System.Text;

namespace GlassIsland.Core;

public static class PreviewText
{
    static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);
    static readonly Encoding StrictUtf16 = new UnicodeEncoding(false, false, true);
    static readonly Encoding StrictUtf16Be = new UnicodeEncoding(true, false, true);

    public static string? Decode(byte[] data, bool truncated)
    {
        Encoding encoding;
        int offset = 0;
        bool utf16 = false;
        if (data.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF })) { encoding = StrictUtf8; offset = 3; }
        else if (data.AsSpan().StartsWith(new byte[] { 0xFF, 0xFE })) { encoding = StrictUtf16; offset = 2; utf16 = true; }
        else if (data.AsSpan().StartsWith(new byte[] { 0xFE, 0xFF })) { encoding = StrictUtf16Be; offset = 2; utf16 = true; }
        else
        {
            if (data.Contains((byte)0)) return null;
            encoding = StrictUtf8;
        }
        if (!utf16 && data.AsSpan(offset).Contains((byte)0)) return null;
        string text;
        try { text = encoding.GetString(data, offset, data.Length - offset); }
        catch (DecoderFallbackException)
        {
            if (utf16 || !truncated) text = Encoding.Latin1.GetString(data, offset, data.Length - offset);
            else
            {
                int length = data.Length;
                while (length > offset && (data[length - 1] & 0xC0) == 0x80) length--;
                if (length > offset && data[length - 1] >= 0xC0) length--;
                try { text = StrictUtf8.GetString(data, offset, length - offset); }
                catch { text = Encoding.Latin1.GetString(data, offset, data.Length - offset); }
            }
        }
        return truncated ? text + "\n…" : text;
    }

    public static string Size(long bytes)
    {
        if (bytes < 1024) return bytes + " B";
        double value = bytes / 1024d;
        string[] units = { "KB", "MB", "GB", "TB" };
        int i = 0;
        while (value >= 1024 && i < units.Length - 1) { value /= 1024; i++; }
        return value.ToString(value >= 10 ? "0.#" : "0.##", Lang.Culture) + " " + units[i];
    }
}
