using System.Globalization;
using System.Text.RegularExpressions;

namespace GlassIsland.Core;

/// <summary>Nota yazılan hatırlatma saati: "@18:30", "@yarın 9:00", "@10dk", "@2 saat".</summary>
public static partial class ReminderTime
{
    static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    // Önünde boşluk şart: e-posta adresleri ve adlar saat sanılmasın.
    [GeneratedRegex(@"(?<!\S)@(?:(?<n>\d{1,3}) ?(?<unit>dk|dakika|sa|saat)|(?<tomorrow>yar[ıiIİ]n) (?<h>\d{1,2})(?:[:.](?<m>\d{2}))?|(?<h>\d{1,2})[:.](?<m>\d{2}))(?!\S)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();

    /// <summary>Saati nottan ayırır. Saat bugün geçtiyse yarınki alınır.</summary>
    public static (string Text, DateTime? At) Parse(string note, DateTime now)
    {
        foreach (Match match in Pattern().Matches(note))
        {
            if (Read(match, now) is not { } at) continue;
            var text = string.Join(' ', note.Remove(match.Index, match.Length).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            return (text.Length > 0 ? text : "Hatırlatma", at);
        }
        return (note, null);
    }

    static DateTime? Read(Match match, DateTime now)
    {
        if (match.Groups["n"].Success)
        {
            int n = int.Parse(match.Groups["n"].ValueSpan, CultureInfo.InvariantCulture);
            if (n == 0) return null;
            return match.Groups["unit"].Value.StartsWith("d", StringComparison.OrdinalIgnoreCase) ? now.AddMinutes(n) : now.AddHours(n);
        }
        int hour = int.Parse(match.Groups["h"].ValueSpan, CultureInfo.InvariantCulture);
        int minute = match.Groups["m"].Success ? int.Parse(match.Groups["m"].ValueSpan, CultureInfo.InvariantCulture) : 0;
        if (hour > 23 || minute > 59) return null;
        var at = now.Date.AddHours(hour).AddMinutes(minute);
        return match.Groups["tomorrow"].Success || at <= now ? at.AddDays(1) : at;
    }

    public static string Format(DateTime at, DateTime now) =>
        at.Date == now.Date ? at.ToString("HH:mm", Turkish)
        : at.Date == now.Date.AddDays(1) ? "yarın " + at.ToString("HH:mm", Turkish)
        : at.ToString("d MMM HH:mm", Turkish);
}
