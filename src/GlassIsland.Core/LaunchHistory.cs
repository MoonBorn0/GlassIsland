using System.Text.Json;

namespace GlassIsland.Core;

public sealed class LaunchHistory
{
    sealed record Entry(int Count, DateTimeOffset LastUsed);

    readonly string _path;
    readonly Dictionary<string, Entry> _entries;
    readonly Dictionary<string, int> _counts;

    public LaunchHistory(string? path = null)
    {
        _path = Path.GetFullPath(path ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "GlassIsland", "launch-history.json"));
        _entries = Load();
        _counts = _entries.ToDictionary(pair => pair.Key, pair => pair.Value.Count);
    }

    public IReadOnlyDictionary<string, int> Counts => _counts;

    public IReadOnlyList<string> Top(int n) => _entries
        .OrderByDescending(pair => pair.Value.Count)
        .ThenByDescending(pair => pair.Value.LastUsed)
        .Take(n).Select(pair => pair.Key).ToArray();

    public void Record(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        var count = _counts.GetValueOrDefault(id);
        if (count < int.MaxValue) count++;
        _counts[id] = count;
        _entries[id] = new Entry(count, DateTimeOffset.UtcNow);

        var temp = $"{_path}.{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            try
            {
                File.WriteAllText(temp, JsonSerializer.Serialize(_entries));
                File.Move(temp, _path, overwrite: true);
            }
            finally { File.Delete(temp); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Disk yazılamıyorsa bu oturumda bellekte tut.
        }
    }

    Dictionary<string, Entry> Load()
    {
        try
        {
            var entries = JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(_path));
            if (entries != null && entries.All(pair => !string.IsNullOrWhiteSpace(pair.Key)
                && pair.Value is { Count: > 0 } && pair.Value.LastUsed != default))
                return entries;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        return new();
    }
}
