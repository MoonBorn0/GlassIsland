namespace GlassIsland.Core;

/// <summary>
/// Dosyanın son <paramref name="window"/> içinde büyüyüp büyümediğini izler. Codex kaydını açık tutarak yazdığı için
/// dosyanın "son değiştirilme" saati iş boyunca ilerlemez; canlılık yalnızca boyuttan anlaşılır.
/// </summary>
public sealed class GrowthTracker(TimeSpan window)
{
    readonly Dictionary<string, (long Length, DateTime? GrewAt)> _files = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="isNew">İlk kez görülen dosya yeni açılmış olabilir: büyümesini beklemeden etkin say.</param>
    public bool IsActive(string path, long length, bool isNew, DateTime now)
    {
        DateTime? grewAt = _files.TryGetValue(path, out var old)
            ? old.Length == length ? old.GrewAt : now
            : isNew ? now : null;
        _files[path] = (length, grewAt);
        return now - grewAt <= window;
    }
}
