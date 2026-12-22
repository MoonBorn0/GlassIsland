namespace GlassIsland.Core;

public sealed record ClipboardItem(string Text, bool Pinned = false);

/// <summary>Kopyalanan metinler (sabitlenenler, sonra en yeni). Yalnızca bellekte durur, diske yazılmaz.</summary>
public sealed class ClipboardHistory
{
    public const int MaxRecent = 20, MaxPinned = 10, MaxText = 100_000;
    readonly List<ClipboardItem> _items = new();

    public event Action? Changed;
    public IReadOnlyList<ClipboardItem> Items => _items;

    public void Add(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxText) return;
        var old = _items.Find(i => i.Text == text);
        if (old is { Pinned: true }) return;
        if (old != null) _items.Remove(old);
        _items.Insert(PinnedCount, new(text));
        Trim();
    }

    public void TogglePin(ClipboardItem item)
    {
        if (!_items.Contains(item) || (!item.Pinned && PinnedCount >= MaxPinned)) return;
        _items.Remove(item);
        _items.Insert(item.Pinned ? PinnedCount : 0, item with { Pinned = !item.Pinned });
        Trim();
    }

    public void Remove(ClipboardItem item)
    {
        if (_items.Remove(item)) Changed?.Invoke();
    }

    /// <param name="keepPinned">false: geçmiş kapatıldı, sabitlenenler de silinir.</param>
    public void Clear(bool keepPinned = true)
    {
        if (_items.RemoveAll(i => !keepPinned || !i.Pinned) > 0) Changed?.Invoke();
    }

    int PinnedCount => _items.Count(i => i.Pinned);

    void Trim()
    {
        int max = PinnedCount + MaxRecent;
        if (_items.Count > max) _items.RemoveRange(max, _items.Count - max);
        Changed?.Invoke();
    }

    /// <summary>Listede tek satırlık önizleme.</summary>
    public static string Preview(string text)
    {
        var line = string.Join(' ', text[..Math.Min(text.Length, 400)].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.Length > 120 ? line[..120] + "…" : line;
    }
}
