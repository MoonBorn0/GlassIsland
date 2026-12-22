using System.Text.Json;

namespace GlassIsland.Core;

/// <summary>Adaya bırakılan dosya ve klasörlerin yolları (en yeni önce). Dosyalar kopyalanmaz ya da taşınmaz.</summary>
public sealed class FileShelf
{
    public const int Max = 50;
    readonly string _file;
    readonly List<string> _paths = new();
    readonly HashSet<string> _selected = new(StringComparer.OrdinalIgnoreCase);

    public event Action? Changed;
    public event Action? SelectionChanged;
    public IReadOnlyList<string> Paths => _paths;
    /// <summary>Seçili dosyalar, raftaki sırayla. Kaydedilmez.</summary>
    public IReadOnlyList<string> Selected => _paths.Where(_selected.Contains).ToList();

    public static string DefaultPath => Path.Combine(Path.GetDirectoryName(AppSettings.DefaultPath)!, "shelf.json");

    public FileShelf(string file)
    {
        _file = file;
        try
        {
            if (File.Exists(file) && JsonSerializer.Deserialize<string?[]>(File.ReadAllText(file)) is { } saved)
                _paths.AddRange(saved.OfType<string>().Where(p => p.Length > 0).Take(Max));
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { }
    }

    public void Add(IEnumerable<string> paths)
    {
        var added = paths.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (added.Count == 0) return;
        _paths.RemoveAll(p => added.Contains(p, StringComparer.OrdinalIgnoreCase));
        _paths.InsertRange(0, added);
        if (_paths.Count > Max) _paths.RemoveRange(Max, _paths.Count - Max);
        Save();
    }

    public void Remove(string path)
    {
        if (_paths.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase)) > 0) Save();
    }

    /// <summary>Dosyayı seçer, seçiliyse bırakır.</summary>
    public void Toggle(string path)
    {
        if (!_paths.Contains(path, StringComparer.OrdinalIgnoreCase)) return;
        if (!_selected.Remove(path)) _selected.Add(path);
        SelectionChanged?.Invoke();
    }

    /// <summary>Bu dosyadan başlayan sürüklemede gidecekler: seçiliyse bütün seçim, değilse yalnızca kendisi.</summary>
    public IReadOnlyList<string> DragSet(string path) => _selected.Contains(path) ? Selected : new[] { path };

    public void RemoveSelected()
    {
        if (_paths.RemoveAll(_selected.Contains) > 0) Save();
    }

    public void Clear()
    {
        if (_paths.Count == 0) return;
        _paths.Clear();
        Save();
    }

    void Save()
    {
        _selected.IntersectWith(_paths);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(_file, JsonSerializer.Serialize(_paths));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* raf bu oturumda çalışır */ }
        Changed?.Invoke();
    }
}
