using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace GlassIsland.Core;

public sealed record Countdown(string Name, string Left, bool Soon);

/// <summary>Ders ve sınav metinlerini ayrıştırır, sıradaki dersi ve kalan süreyi hesaplar.</summary>
public static partial class LessonPlan
{
    public static Countdown? CountdownFor(IReadOnlyList<Lesson> lessons, IReadOnlyList<Exam> exams, DateTime now)
    {
        var candidates = new List<(DateTime At, string Name, bool Exam)>();
        foreach (var lesson in lessons)
        {
            var next = Next([lesson], now);
            if (next is { Running: false } item && item.Start > now && item.Start - now <= TimeSpan.FromMinutes(60))
                candidates.Add((item.Start, lesson.Name, false));
        }
        foreach (var exam in exams)
            if (exam.HasTime && exam.At > now && exam.At - now <= TimeSpan.FromMinutes(60))
                candidates.Add((exam.At, exam.Name, true));
        if (candidates.Count > 0)
        {
            var soon = candidates.OrderBy(x => x.At).ThenByDescending(x => x.Exam).First();
            return new(soon.Name, Lang.F("{0} dk", Math.Max(1, (int)Math.Ceiling((soon.At - now).TotalMinutes))), true);
        }
        var examNext = exams.Where(e => !IsPast(e.At, e.HasTime, now) && (e.At.Date - now.Date).Days <= 14)
            .OrderBy(e => e.HasTime ? e.At : e.At.Date).FirstOrDefault();
        if (examNext == null) return null;
        int days = (examNext.At.Date - now.Date).Days;
        if (days == 0 && !examNext.HasTime) return new(examNext.Name, Lang.T("bugün"), false);
        if (days == 1) return new(examNext.Name, Lang.T("yarın"), false);
        if (days > 1) return new(examNext.Name, Lang.F("{0} gün", days), false);
        int mins = (int)Math.Ceiling((examNext.At - now).TotalMinutes);
        int hours = mins / 60;
        return new(examNext.Name, mins % 60 == 0 ? Lang.F("{0} sa", hours) : Lang.F("{0} sa {1} dk", hours, mins % 60), false);
    }

    public const int MaxLength = 60;

    // "<gün> <başlangıç>-<bitiş>" kalıbı; adında gün geçen dersleri karıştırmaz.
    [GeneratedRegex(@"(?<!\S)(?<day>[\p{L}\u0307]+)\s+(?<sh>\d{1,2})[:.](?<sm>\d{2})\s*[-–]\s*(?<eh>\d{1,2})[:.](?<em>\d{2})(?!\S)")]
    private static partial Regex LessonPattern();

    // Sayısal tarih: "Fizik 12.01.2027" ya da "Fizik 12.01.2027 14:00".
    [GeneratedRegex(@"\s+(?<d>\d{1,2})(?<sep>[./])(?<m>\d{1,2})\k<sep>(?<y>\d{4})(?:\s+(?<h>\d{1,2})[:.](?<min>\d{2}))?\s*$")]
    private static partial Regex NumericExamPattern();

    // Ay adıyla tarih: "Fizik 12 Ocak 14:00", "Fizik 12 Ocak", "Physics 12 January 2027".
    [GeneratedRegex(@"\s+(?<d>\d{1,2})\s+(?<month>[\p{L}\u0307]+)(?:\s+(?<y>\d{4}))?(?:\s+(?<h>\d{1,2})[:.](?<min>\d{2}))?\s*$")]
    private static partial Regex NamedExamPattern();

    public static Lesson? ParseLesson(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        foreach (Match match in LessonPattern().Matches(text))
        {
            if (!TryParseDay(match.Groups["day"].Value, out var day)) continue;
            if (!TryParseTime(match.Groups["sh"].ValueSpan, match.Groups["sm"].ValueSpan, out var start)) return null;
            if (!TryParseTime(match.Groups["eh"].ValueSpan, match.Groups["em"].ValueSpan, out var end)) return null;
            if (end <= start) return null;
            var name = Clean(text[..match.Index]);
            var place = Clean(text[(match.Index + match.Length)..]);
            if (name.Length is 0 or > MaxLength || place.Length > MaxLength) return null;
            return new Lesson(name, day, start, end, place);
        }
        return null;
    }

    public static Exam? ParseExam(string? text, DateTime now)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        var numeric = NumericExamPattern().Match(text);
        if (numeric.Success)
        {
            if (!TryReadTime(numeric, out bool hasTime, out int hour, out int minute)) return null;
            int day = int.Parse(numeric.Groups["d"].ValueSpan, CultureInfo.InvariantCulture);
            int month = int.Parse(numeric.Groups["m"].ValueSpan, CultureInfo.InvariantCulture);
            int year = int.Parse(numeric.Groups["y"].ValueSpan, CultureInfo.InvariantCulture);
            return BuildExam(Clean(text[..numeric.Index]), day, month, year, hasTime, hour, minute, now);
        }

        var named = NamedExamPattern().Match(text);
        if (named.Success)
        {
            if (!TryParseMonth(named.Groups["month"].Value, out int month)) return null;
            if (!TryReadTime(named, out bool hasTime, out int hour, out int minute)) return null;
            int day = int.Parse(named.Groups["d"].ValueSpan, CultureInfo.InvariantCulture);
            int? year = named.Groups["y"].Success
                ? int.Parse(named.Groups["y"].ValueSpan, CultureInfo.InvariantCulture)
                : null;
            return BuildExam(Clean(text[..named.Index]), day, month, year, hasTime, hour, minute, now);
        }

        return null;
    }

    public static (Lesson Lesson, DateTime Start, DateTime End, bool Running)? Next(IReadOnlyList<Lesson> lessons, DateTime now)
    {
        if (lessons.Count == 0) return null;

        (Lesson Lesson, DateTime Start, DateTime End)? running = null;
        (Lesson Lesson, DateTime Start, DateTime End)? upcoming = null;

        foreach (var lesson in lessons)
        {
            if (lesson.End <= lesson.Start) continue;
            int offset = ((int)lesson.Day - (int)now.DayOfWeek + 7) % 7;
            var day = now.Date.AddDays(offset);
            var start = day + lesson.Start.ToTimeSpan();
            var end = day + lesson.End.ToTimeSpan();

            if (offset == 0 && start <= now && now < end)
            {
                if (running == null || end < running.Value.End || (end == running.Value.End && start < running.Value.Start))
                    running = (lesson, start, end);
                continue;
            }

            if (start <= now)
            {
                start = start.AddDays(7);
                end = end.AddDays(7);
            }

            if (upcoming == null || start < upcoming.Value.Start || (start == upcoming.Value.Start && end < upcoming.Value.End))
                upcoming = (lesson, start, end);
        }

        if (running is { } r) return (r.Lesson, r.Start, r.End, true);
        if (upcoming is { } u) return (u.Lesson, u.Start, u.End, false);
        return null;
    }

    public static int DaysLeft(Exam exam, DateTime now) => (exam.At.Date - now.Date).Days;

    public static IReadOnlyList<Exam> Upcoming(IReadOnlyList<Exam> exams, DateTime now) =>
        exams.Where(e => !IsPast(e.At, e.HasTime, now))
             .OrderBy(e => e.HasTime ? e.At : e.At.Date)
             .ThenBy(e => e.HasTime)
             .ToList();

    public static string RemainingText(DateTime start, DateTime now)
    {
        int totalMinutes = Math.Max(1, (int)Math.Ceiling((start - now).TotalMinutes));
        if (totalMinutes < 60) return Lang.F("{0} dk sonra", totalMinutes);
        if (totalMinutes < 24 * 60)
        {
            int hours = totalMinutes / 60;
            int minutes = totalMinutes % 60;
            return minutes == 0 ? Lang.F("{0} sa sonra", hours) : Lang.F("{0} sa {1} dk sonra", hours, minutes);
        }
        int days = (start.Date - now.Date).Days;
        return days <= 1 ? Lang.T("Yarın") : Lang.F("{0} gün sonra", days);
    }

    public static string ExamDaysText(int days) => days switch
    {
        <= 0 => Lang.T("Bugün"),
        1 => Lang.T("Yarın"),
        _ => Lang.F("{0} gün", days),
    };

    public static string ExamDaysText(Exam exam, DateTime now) => ExamDaysText(DaysLeft(exam, now));

    static Exam? BuildExam(string name, int day, int month, int? year, bool hasTime, int hour, int minute, DateTime now)
    {
        if (name.Length is 0 or > MaxLength) return null;
        if (month is < 1 or > 12 || day is < 1 or > 31) return null;

        if (year is { } given)
        {
            if (given is < 1 or > 9999 || day > DateTime.DaysInMonth(given, month)) return null;
            var at = hasTime ? new DateTime(given, month, day, hour, minute, 0) : new DateTime(given, month, day);
            return IsPast(at, hasTime, now) ? null : new Exam(name, at, hasTime);
        }

        // Yıl verilmediyse bugünden başlayarak uygun ilk tarih (29 Şubat için sıradaki artık yıl).
        int maxYear = Math.Min(9999, now.Year + 8);
        for (int y = now.Year; y <= maxYear; y++)
        {
            if (day > DateTime.DaysInMonth(y, month)) continue;
            var at = hasTime ? new DateTime(y, month, day, hour, minute, 0) : new DateTime(y, month, day);
            if (!IsPast(at, hasTime, now)) return new Exam(name, at, hasTime);
        }
        return null;
    }

    static bool IsPast(DateTime at, bool hasTime, DateTime now) =>
        hasTime ? at < now : at.Date < now.Date;

    static bool TryReadTime(Match match, out bool hasTime, out int hour, out int minute)
    {
        hasTime = match.Groups["h"].Success;
        if (!hasTime)
        {
            hour = minute = 0;
            return true;
        }
        hour = int.Parse(match.Groups["h"].ValueSpan, CultureInfo.InvariantCulture);
        minute = int.Parse(match.Groups["min"].ValueSpan, CultureInfo.InvariantCulture);
        return hour <= 23 && minute <= 59;
    }

    static bool TryParseTime(ReadOnlySpan<char> h, ReadOnlySpan<char> m, out TimeOnly time)
    {
        int hour = int.Parse(h, CultureInfo.InvariantCulture);
        int minute = int.Parse(m, CultureInfo.InvariantCulture);
        if (hour > 23 || minute > 59)
        {
            time = default;
            return false;
        }
        time = new TimeOnly(hour, minute);
        return true;
    }

    static bool TryParseDay(string token, out DayOfWeek day)
    {
        switch (Fold(token))
        {
            case "pazartesi" or "pzt" or "monday" or "mon": day = DayOfWeek.Monday; return true;
            case "sali" or "sal" or "tuesday" or "tue": day = DayOfWeek.Tuesday; return true;
            case "carsamba" or "car" or "wednesday" or "wed": day = DayOfWeek.Wednesday; return true;
            case "persembe" or "per" or "thursday" or "thu": day = DayOfWeek.Thursday; return true;
            case "cuma" or "cum" or "friday" or "fri": day = DayOfWeek.Friday; return true;
            case "cumartesi" or "cmt" or "saturday" or "sat": day = DayOfWeek.Saturday; return true;
            case "pazar" or "paz" or "sunday" or "sun": day = DayOfWeek.Sunday; return true;
            default: day = default; return false;
        }
    }

    static bool TryParseMonth(string token, out int month)
    {
        month = Fold(token) switch
        {
            "ocak" or "oca" or "january" or "jan" => 1,
            "subat" or "sub" or "february" or "feb" => 2,
            "mart" or "mar" or "march" => 3,
            "nisan" or "nis" or "april" or "apr" => 4,
            "mayis" or "may" => 5,
            "haziran" or "haz" or "june" or "jun" => 6,
            "temmuz" or "tem" or "july" or "jul" => 7,
            "agustos" or "agu" or "august" or "aug" => 8,
            "eylul" or "eyl" or "september" or "sep" or "sept" => 9,
            "ekim" or "eki" or "october" or "oct" => 10,
            "kasim" or "kas" or "november" or "nov" => 11,
            "aralik" or "ara" or "december" or "dec" => 12,
            _ => 0,
        };
        return month > 0;
    }

    // Türkçe harfleri ve İ/I farkını tek biçime indirir.
    static string Fold(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (c == '\u0307') continue;
            sb.Append(c switch
            {
                'İ' or 'I' or 'ı' or 'i' => 'i',
                'Ç' or 'ç' => 'c',
                'Ğ' or 'ğ' => 'g',
                'Ö' or 'ö' => 'o',
                'Ş' or 'ş' => 's',
                'Ü' or 'ü' => 'u',
                _ => char.ToLowerInvariant(c),
            });
        }
        return sb.ToString();
    }

    static string Clean(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
