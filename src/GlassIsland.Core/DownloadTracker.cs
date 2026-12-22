namespace GlassIsland.Core;

/// <param name="Name">Dosya adı (geçici uzantısız).</param>
/// <param name="Path">Biten dosyanın yolu.</param>
public sealed record DownloadInfo(string Name, long Bytes, long BytesPerSecond, bool Done, string? Path = null);

/// <summary>
/// Tarayıcıların yarım dosyalarını adlarından ve boylarından izler. Toplam boyut yarım dosyada yazmaz, bu yüzden yüzde yoktur.
/// </summary>
public sealed class DownloadTracker
{
    static readonly string[] Partial = { ".crdownload", ".part", ".partial", ".opdownload" };
    /// <summary>Bu kadar süre büyümeyen (duraklatılmış) indirme gösterilmez.</summary>
    public static readonly TimeSpan QuietAfter = TimeSpan.FromSeconds(30);

    sealed class Item
    {
        public long Bytes = -1, Speed;
        public DateTime At;
        public DateTime? Grew;
    }

    readonly Dictionary<string, Item> _items = new(StringComparer.OrdinalIgnoreCase);

    public bool Any => _items.Count > 0;
    public IReadOnlyList<string> Files => _items.Keys.ToList();

    /// <summary>Yarım dosyanın gerçek adı; yarım dosya değilse null.</summary>
    public static string? NameOf(string file)
    {
        var end = Partial.FirstOrDefault(p => file.EndsWith(p, StringComparison.OrdinalIgnoreCase));
        return end == null || end.Length == file.Length ? null : file[..^end.Length];
    }

    public void Add(string file)
    {
        if (NameOf(file) != null) _items.TryAdd(file, new Item());
    }

    public void Removed(string file) => _items.Remove(file);

    public void Size(string file, long bytes, DateTime now)
    {
        Add(file);
        if (!_items.TryGetValue(file, out var item)) return;
        if (item.Bytes >= 0 && bytes > item.Bytes)
        {
            item.Grew = now;
            double seconds = (now - item.At).TotalSeconds;
            if (seconds > 0) item.Speed = (long)((bytes - item.Bytes) / seconds);
        }
        else item.Speed = 0;
        (item.Bytes, item.At) = (bytes, now);
    }

    /// <summary>Yarım dosya asıl adını aldıysa biten indirmeyi döndürür.</summary>
    public DownloadInfo? Renamed(string from, string to, long bytes)
    {
        if (!_items.Remove(from, out var item)) return null;
        if (NameOf(to) == null) return new(to, bytes, 0, true);
        _items[to] = item;
        return null;
    }

    /// <summary>En son büyüyen indirme.</summary>
    public DownloadInfo? Current(DateTime now)
    {
        var (file, item) = _items.Where(i => now - i.Value.Grew < QuietAfter).OrderByDescending(i => i.Value.Grew).FirstOrDefault();
        return file == null ? null : new(NameOf(file)!, item.Bytes, item.Speed, false);
    }

    public static string SizeText(long bytes)
    {
        double size = Math.Ceiling(bytes / 1024.0);
        var unit = "KB";
        foreach (var next in new[] { "MB", "GB" })
        {
            if (size < 1024) break;
            size /= 1024;
            unit = next;
        }
        return size.ToString(size < 100 && unit != "KB" ? "0.#" : "0", Lang.Culture) + " " + unit;
    }
}
