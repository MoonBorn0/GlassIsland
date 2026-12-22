using System.Text.Json;

namespace GlassIsland.Core;

/// <summary>Düzendeki bir pencere. Konum, ekranın çalışma alanına oranla (0-1) tutulur; çözünürlük değişse de yerini bulur.</summary>
/// <param name="Screen">Ekranın Windows adı (ör. "\\.\DISPLAY2"); ekran takılı değilse ana ekran kullanılır.</param>
public sealed record WorkspaceWindow(string Name, string? AppId, string? Exe, string Screen,
    double X, double Y, double Width, double Height, bool Maximized)
{
    // Windows'un görünmez pencere kenarları ekranın dışına biraz taşar.
    const int Border = 16;

    /// <summary>Oranı çalışma alanının piksellerine çevirir ve pencereyi ekranın içinde tutar.</summary>
    public (int X, int Y, int Width, int Height) Place((int Left, int Top, int Width, int Height) work)
    {
        int width = Math.Clamp((int)Math.Round(Width * work.Width), Math.Min(200, work.Width), work.Width + 2 * Border);
        int height = Math.Clamp((int)Math.Round(Height * work.Height), Math.Min(150, work.Height), work.Height + Border);
        int x = Math.Clamp((int)Math.Round(X * work.Width), -Border, work.Width - width + Border);
        int y = Math.Clamp((int)Math.Round(Y * work.Height), 0, Math.Max(0, work.Height - height + Border));
        return (work.Left + x, work.Top + y, width, height);
    }
}

public sealed record Workspace(string Name, IReadOnlyList<WorkspaceWindow> Windows);

/// <summary>Kayıtlı çalışma düzenleri ("Ders", "Kod"…).</summary>
public sealed class WorkspaceList
{
    public const int Max = 20, MaxName = 40;
    readonly string _file;
    readonly List<Workspace> _items = new();

    public event Action? Changed;
    public IReadOnlyList<Workspace> Items => _items;

    public static string DefaultPath => Path.Combine(Path.GetDirectoryName(AppSettings.DefaultPath)!, "workspaces.json");

    public WorkspaceList(string file)
    {
        _file = file;
        try
        {
            if (File.Exists(file) && JsonSerializer.Deserialize<Workspace?[]>(File.ReadAllText(file)) is { } saved)
                _items.AddRange(saved.OfType<Workspace>()
                    .Where(w => !string.IsNullOrWhiteSpace(w.Name) && w.Windows?.Count > 0 && w.Windows.All(x => x != null))
                    .Take(Max));
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { }
    }

    static string Clean(string name)
    {
        name = name.Trim();
        return name.Length > MaxName ? name[..MaxName].TrimEnd() : name;
    }

    int IndexOf(string name) => _items.FindIndex(w => string.Equals(w.Name, name, StringComparison.CurrentCultureIgnoreCase));
    public Workspace? Find(string name) => IndexOf(Clean(name)) is >= 0 and var i ? _items[i] : null;

    /// <summary>Aynı adlı düzenin yerine geçer. Ad boşsa, pencere yoksa ya da liste doluysa false.</summary>
    public bool Save(string name, IReadOnlyList<WorkspaceWindow> windows)
    {
        name = Clean(name);
        if (name.Length == 0 || windows.Count == 0) return false;
        int index = IndexOf(name);
        if (index < 0 && _items.Count >= Max) return false;
        if (index < 0) _items.Add(new(name, windows));
        else _items[index] = new(name, windows);
        Write();
        return true;
    }

    /// <summary>Yeni ad boşsa ya da başka bir düzende kullanılıyorsa false.</summary>
    public bool Rename(string name, string newName)
    {
        newName = Clean(newName);
        int index = IndexOf(name), taken = IndexOf(newName);
        if (index < 0 || newName.Length == 0 || taken >= 0 && taken != index) return false;
        _items[index] = _items[index] with { Name = newName };
        Write();
        return true;
    }

    public void Remove(string name)
    {
        if (IndexOf(name) is not (>= 0 and var index)) return;
        _items.RemoveAt(index);
        Write();
    }

    void Write()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(_file + ".tmp", JsonSerializer.Serialize(_items, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(_file + ".tmp", _file, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* liste bu oturumda geçerli */ }
        Changed?.Invoke();
    }
}
