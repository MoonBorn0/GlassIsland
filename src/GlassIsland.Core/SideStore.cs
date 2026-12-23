using System.Text.Json;

namespace GlassIsland.Core;

/// <summary>Haftalık ders.</summary>
public sealed record Lesson(string Name, DayOfWeek Day, TimeOnly Start, TimeOnly End, string Place = "");

/// <param name="HasTime">Saat yazılmadıysa <paramref name="At"/> günün başıdır.</param>
public sealed record Exam(string Name, DateTime At, bool HasTime);

/// <summary>Kenar çubuğunun kaydettikleri.</summary>
public sealed record SideData
{
    public List<string> ProjectRoots { get; init; } = new();
    public List<string> FavoriteFolders { get; init; } = new();
    /// <summary>Yapışkan not olarak gösterilen .md dosyaları.</summary>
    public List<string> StickyNotes { get; init; } = new();
    public List<Lesson> Lessons { get; init; } = new();
    public List<Exam> Exams { get; init; } = new();
    /// <summary>Son açık sekme.</summary>
    public string Tab { get; set; } = "";
    public bool Wide { get; set; }
}

public sealed class SideStore
{
    readonly string _file;
    bool _unreadable;

    public SideData Data { get; } = new();
    public event Action? Changed;

    public static string DefaultPath => Path.Combine(Path.GetDirectoryName(AppSettings.DefaultPath)!, "side.json");

    public SideStore(string file)
    {
        _file = file;
        try
        {
            if (!File.Exists(file)) return;
            if (JsonSerializer.Deserialize<SideData>(File.ReadAllText(file)) is not { } saved) return;
            // Elle düzenlenmiş dosyada null liste ya da öğe olabilir.
            Data = new SideData
            {
                ProjectRoots = Clean(saved.ProjectRoots), FavoriteFolders = Clean(saved.FavoriteFolders),
                Lessons = Clean(saved.Lessons), Exams = Clean(saved.Exams), StickyNotes = Clean(saved.StickyNotes), Tab = saved.Tab ?? "", Wide = saved.Wide,
            };
            Data.Lessons.RemoveAll(l => string.IsNullOrWhiteSpace(l.Name));
            Data.Exams.RemoveAll(e => string.IsNullOrWhiteSpace(e.Name));
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { _unreadable = true; }

        static List<T> Clean<T>(List<T>? items) where T : class => items?.Where(i => i != null).ToList() ?? new();
    }

    public void Update(Action<SideData> change)
    {
        change(Data);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            // Okunamayan dosyada kullanıcının dersleri olabilir: üzerine yazmadan önce kenara koy.
            if (_unreadable && File.Exists(_file)) File.Copy(_file, _file + ".bozuk", overwrite: true);
            _unreadable = false;
            var temp = _file + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(Data));
            File.Move(temp, _file, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* bu oturumda durur */ }
        Changed?.Invoke();
    }
}
