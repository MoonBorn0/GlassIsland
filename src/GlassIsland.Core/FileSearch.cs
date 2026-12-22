namespace GlassIsland.Core;

public sealed record FoundFile(string Path, DateTime Modified, bool Folder = false);

/// <summary>Windows arama dizini için sorgu ve sonuçların sıralanması.</summary>
public static class FileSearch
{
    public const int MinLength = 2;

    // Aranan dosya hiç bunların içinde olmaz; geliştirici klasörleri sonuçları doldurur.
    static readonly HashSet<string> Noise = new(StringComparer.OrdinalIgnoreCase)
        { "node_modules", "bin", "obj", "AppData", "__pycache__", "site-packages", "Code Cache", "$RECYCLE.BIN" };

    /// <summary>Adındaki kelimeler sorgudaki kelimelerle başlayan dosyalar, en yeni önce. Aranacak harf yoksa null.</summary>
    /// <param name="root">Aranacak klasör, ör. "C:\Users\Ali".</param>
    public static string? Sql(string query, string root, int top = 200)
    {
        var words = Words(query);
        if (words.Length == 0 || words.Sum(w => w.Length) < MinLength) return null;
        var contains = string.Join(" AND ", words.Select(w => $"\"{w}*\""));
        return $"SELECT TOP {top} System.ItemUrl, System.DateModified, System.ItemType FROM SystemIndex " +
               $"WHERE SCOPE='file:{root.Replace('\\', '/').Replace("'", "''")}' AND CONTAINS(System.FileName, '{contains}') " +
               "ORDER BY System.DateModified DESC";
    }

    // Yalnızca harf ve rakam kalır: sorgu diline tırnak ya da işleç geçemez.
    static string[] Words(string query) =>
        new string(query.Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(6).ToArray();

    /// <summary>"file:C:/Users/Ali/a.pdf" → "C:\Users\Ali\a.pdf"; dosya adresi değilse null.</summary>
    public static string? PathOf(string? url) =>
        url != null && url.StartsWith("file:", StringComparison.OrdinalIgnoreCase) && url.Length > 7 && url[6] == ':'
            ? url[5..].Replace('/', '\\') : null;

    public static IReadOnlyList<FoundFile> Rank(IEnumerable<FoundFile> files, string query, string root, int max) =>
        files.Where(f => !Hidden(f.Path, root))
            .OrderByDescending(f => LauncherSearch.Score(Path.GetFileNameWithoutExtension(f.Path), query))
            .ThenByDescending(f => f.Modified)
            .Take(max).ToArray();

    static bool Hidden(string path, string root)
    {
        var inside = path.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? path[root.Length..] : path;
        var parts = inside.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 0 || parts.Any(p => p[0] is '.' or '~' || Noise.Contains(p))
            || parts[^1].Equals("desktop.ini", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>"C:\Users\Ali\Desktop\Ders" → "Desktop › Ders".</summary>
    public static string Folder(string path, string root)
    {
        var folder = Path.GetDirectoryName(path) ?? path;
        if (folder.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)) folder = folder[(root.Length + 1)..];
        return folder.TrimEnd('\\').Replace("\\", " › ");
    }
}
