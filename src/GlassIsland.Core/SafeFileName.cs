using System.Globalization;
using System.Text;

namespace GlassIsland.Core;

public static class SafeFileName
{
    // Klasör açılınca Windows bunların gösterdiği (ağdaki olabilen) simgeyi kendiliğinden okur; tarayıcılar da böyle yeniden adlandırır.
    static readonly string[] Shortcuts = { ".lnk", ".url", ".scf", ".pif", ".library-ms", ".searchconnector-ms", ".search-ms", ".theme", ".themepack", ".website" };

    public static string Clean(string name)
    {
        name = CleanName(name);
        return Shortcuts.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase) ? name + ".download" : name;
    }

    static string CleanName(string name)
    {
        var result = new StringBuilder();
        foreach (var rune in name.AsSpan(name.LastIndexOfAny(['/', '\\']) + 1).EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format) continue;
            if (rune.IsAscii && "<>:\"/\\|?*".Contains((char)rune.Value)) continue;
            result.Append(rune.ToString());
        }

        name = result.ToString().TrimStart(' ').TrimEnd('.', ' ');
        if (name.Length > 120)
        {
            string extension = Prefix(Path.GetExtension(name), 20);
            name = (Prefix(Path.GetFileNameWithoutExtension(name), 120 - extension.Length) + extension).TrimEnd('.', ' ');
        }
        if (name.Length == 0) return "dosya";

        string stem = name.Split('.', 2)[0].TrimEnd(' ').ToUpperInvariant();
        if (stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$"
            || (stem.Length == 4 && stem[..3] is "COM" or "LPT" && "0123456789⁰¹²³⁴⁵⁶⁷⁸⁹".Contains(stem[3]))
            || name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
            return name.Length == 120 ? CleanName("_" + name) : "_" + name;
        return name;
    }

    static string Prefix(string text, int length)
    {
        if (text.Length <= length) return text;
        return text[..(char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)];
    }

    public static string Unique(string folder, string name)
    {
        name = Clean(name);
        string path = Path.Combine(folder, name);
        for (int i = 2; Path.Exists(path); i++)
            path = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(name)} ({i}){Path.GetExtension(name)}");
        return path;
    }

    internal static string Move(string source, string folder, string name)
    {
        while (true)
        {
            string path = Unique(folder, name);
            try
            {
                File.Move(source, path);
                return path;
            }
            catch (IOException) when (Path.Exists(path)) { }
        }
    }
}
