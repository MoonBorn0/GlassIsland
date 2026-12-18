using System.Text.Json;

namespace GlassIsland.Core;

public sealed class LaunchHistory
{
    sealed record Entry(int Count, DateTimeOffset LastUsed);

    readonly string _path;
    readonly Dictionary<string, Entry> _entries;
    readonly Dictionary<string, int> _counts;
    readonly HashSet<string> _hidden;

    public LaunchHistory(string? path = null)
    {
        _path = Path.GetFullPath(path ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "GlassIsland", "launch-history.json"));
        _entries = Load();
        _counts = _entries.ToDictionary(pair => pair.Key, pair => pair.Value.Count);
        _hidden = LoadHidden();
    }

    string HiddenPath => Path.ChangeExtension(_path, ".hidden.json");

    /// <summary>Kullanıcının sık kullanılanlardan kaldırdığı kimlikler (yeniden açılınca listeden çıkar).</summary>
    public IReadOnlySet<string> Hidden => _hidden;

    /// <summary>Sık kullanılanlardan kaldırır: sayaç silinir, uygulama varsayılan öneri olarak da gösterilmez.</summary>
    public void Remove(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        _entries.Remove(id);
        _counts.Remove(id);
        _hidden.Add(id);
        Save(_path, _entries);
        Save(HiddenPath, _hidden);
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
        Save(_path, _entries);
        if (_hidden.Remove(id)) Save(HiddenPath, _hidden);
    }

    static void Save<T>(string path, T value)
    {
        var temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            try
            {
                File.WriteAllText(temp, JsonSerializer.Serialize(value));
                File.Move(temp, path, overwrite: true);
            }
            finally { File.Delete(temp); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Disk yazılamıyorsa bu oturumda bellekte tut.
        }
    }

    HashSet<string> LoadHidden()
    {
        try
        {
            if (JsonSerializer.Deserialize<string[]>(File.ReadAllText(HiddenPath)) is { } ids)
                return new(ids.Where(id => !string.IsNullOrWhiteSpace(id)), StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        return new(StringComparer.OrdinalIgnoreCase);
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
