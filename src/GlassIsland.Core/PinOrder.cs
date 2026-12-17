using System.Text;

namespace GlassIsland.Core;

/// <summary>
/// Windows görev çubuğu sabitlerinin sırası: HKCU\...\Explorer\Taskband\Favorites verisinde her sabit (kısayol dosya adı ya da
/// Store uygulaması kimliği, UTF-16) görev çubuğundaki sırayla geçer. Biçim belgelenmediği için ayrıştırmak yerine bilinen
/// anahtarların veride ilk geçtiği yere göre sıralarız.
/// </summary>
public static class PinOrder
{
    /// <summary>Veride geçen anahtarlar, ilk geçtikleri sıraya göre; geçmeyenler atlanır.</summary>
    public static IReadOnlyList<string> Order(byte[]? blob, IEnumerable<string> keys)
    {
        if (blob == null || blob.Length == 0) return [];
        var found = new List<(int Index, string Key)>();
        foreach (var key in keys.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            int i = IndexOf(blob, Encoding.Unicode.GetBytes(key));
            if (i < 0) i = IndexOf(blob, Encoding.Unicode.GetBytes(key.ToUpperInvariant()));
            if (i >= 0) found.Add((i, key));
        }
        return found.OrderBy(f => f.Index).Select(f => f.Key).ToList();
    }

    static int IndexOf(byte[] data, byte[] pattern)
    {
        if (pattern.Length == 0) return -1;
        return data.AsSpan().IndexOf(pattern);
    }
}
