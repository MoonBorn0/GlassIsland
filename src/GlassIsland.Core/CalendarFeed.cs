using System.Text;
using Ical.Net;
using Ical.Net.DataTypes;
using Ical.Net.Evaluation;
using Entry = Ical.Net.CalendarComponents.CalendarEvent;

namespace GlassIsland.Core;

public sealed record CalendarEvent(string Title, DateTime Start, DateTime End, bool AllDay, string? Location);

public static class MonthGrid
{
    public static DateOnly[] Build(int year, int month)
    {
        var first = new DateOnly(year, month, 1);
        var monday = first.AddDays(-((int)first.DayOfWeek + 6) % 7);
        return Enumerable.Range(0, 42).Select(monday.AddDays).ToArray();
    }
}

public sealed class CalendarFeed
{
    const int Limit = 1000;
    readonly Entry[] _entries;

    CalendarFeed(IEnumerable<Entry> entries) => _entries = entries.ToArray();

    public static CalendarFeed? Parse(string ics)
    {
        if (string.IsNullOrWhiteSpace(ics)) return null;
        ics = ics.Trim().TrimStart('\uFEFF');
        if (!ics.StartsWith("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase) ||
            !ics.EndsWith("END:VCALENDAR", StringComparison.OrdinalIgnoreCase)) return null;
        try { return Calendar.Load(ics) is { } calendar ? new(calendar.Events) : null; }
        catch
        {
            // Tek bir hatalı kural tüm takvimin okunmasını engelleyebilir.
            var entries = new List<Entry>();
            using var reader = new StringReader(ics);
            var block = new StringBuilder();
            while (reader.ReadLine() is { } line)
            {
                if (line.Equals("BEGIN:VEVENT", StringComparison.OrdinalIgnoreCase))
                    block.Clear().AppendLine("BEGIN:VCALENDAR").AppendLine("VERSION:2.0");
                if (block.Length == 0) continue;
                block.AppendLine(line);
                if (!line.Equals("END:VEVENT", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    if (Calendar.Load(block.AppendLine("END:VCALENDAR").ToString()) is { } calendar)
                        entries.AddRange(calendar.Events);
                }
                catch { }
                block.Clear();
            }
            return entries.Count == 0 ? null : new(entries);
        }
    }

    static DateTime Local(CalDateTime time, TimeZoneInfo zone) =>
        !time.HasTime || time.IsFloating ? time.Value : TimeZoneInfo.ConvertTimeFromUtc(time.AsUtc, zone);

    public IReadOnlyList<CalendarEvent> Events(DateTime from, DateTime to, TimeZoneInfo zone)
    {
        if (from >= to) return [];
        var replaced = new HashSet<(string?, DateTime)>();
        foreach (var entry in _entries)
        {
            try
            {
                if (entry.RecurrenceIdentifier is { } id) replaced.Add((entry.Uid, Local(id.StartTime, zone)));
            }
            catch { }
        }

        var events = new PriorityQueue<CalendarEvent, (long Day, bool AllDay, long Time)>();
        var options = new EvaluationOptions { MaxUnmatchedIncrementsLimit = 1000 };
        foreach (var entry in _entries)
        {
            try
            {
                if (entry.DtStart == null || string.Equals(entry.Status, "CANCELLED", StringComparison.OrdinalIgnoreCase)) continue;
                // Eski EXRULE biçimi sonsuz bir dizinin tamamını eleyip ilk sonucu bekletebilir.
                if (entry.Properties.Any(p => p.Name == "EXRULE") || entry.Properties.Count(p => p.Name == "RRULE") > 1) continue;
                string title = string.IsNullOrWhiteSpace(entry.Summary) ? Lang.T("(başlıksız)") : entry.Summary;
                var start = entry.DtStart;
                var lower = DateTime.SpecifyKind(from, DateTimeKind.Unspecified);
                if (start.HasTime && !start.IsFloating)
                    lower = new CalDateTime(TimeZoneInfo.ConvertTimeToUtc(lower, zone)).ToTimeZone(start.TzId).Value;
                lower -= entry.EffectiveDuration.ToTimeSpanUnspecified();
                var series = SkipPast(entry, lower);
                if (series == null) continue;
                foreach (var occurrence in series.GetOccurrences(new CalDateTime(lower, start.TzId), options))
                {
                    var period = occurrence.Period;
                    var begin = Local(period.StartTime, zone);
                    if (begin >= to) break;
                    var end = period.EffectiveEndTime is { } finish ? Local(finish, zone) : begin;
                    if (begin < from && end <= from) continue;
                    if (entry.RecurrenceIdentifier == null && replaced.Contains((entry.Uid, begin))) continue;
                    bool allDay = !period.StartTime.HasTime;
                    // Kuyruğun başında en geç etkinlik var, böylece bellekte yalnızca ilk 1000 kayıt kalır.
                    var priority = (-begin.Date.Ticks, allDay, -begin.Ticks);
                    if (events.Count == Limit)
                    {
                        events.TryPeek(out _, out var last);
                        if (priority.CompareTo(last) <= 0) break;
                        events.Dequeue();
                    }
                    events.Enqueue(new(title, begin, end, allDay, entry.Location), priority);
                }
            }
            catch { /* Bozuk bir etkinlik diğerlerini gizlemesin. */ }
        }
        var result = new CalendarEvent[events.Count];
        for (int i = result.Length - 1; i >= 0; i--) result[i] = events.Dequeue();
        return result;
    }

    // Ical.Net eski bir diziyi başlangıcından itibaren saniye saniye tarayabilir.
    static Entry? SkipPast(Entry entry, DateTime lower)
    {
        if (entry.RecurrenceRule is not { } rule) return entry;
        long seconds = rule.Frequency switch
        {
            FrequencyType.Secondly => 1,
            FrequencyType.Minutely => 60,
            FrequencyType.Hourly => 3600,
            _ => 0
        };
        if (seconds == 0) return entry;
        long step = seconds * rule.Interval;
        if (step <= 0 || !entry.DtStart!.HasTime) return null;
        long skip = (long)(lower - entry.DtStart!.Value).TotalSeconds / step - 1;
        if (skip <= 0) return entry;
        // BY kurallarında bir aralıkta birden çok eşleşme olabilir.
        if (rule.Count != null && (rule.BySecond.Count + rule.ByMinute.Count + rule.ByHour.Count +
            rule.ByDay.Count + rule.ByMonthDay.Count + rule.ByYearDay.Count + rule.ByWeekNo.Count +
            rule.ByMonth.Count + rule.BySetPosition.Count > 0))
            return skip > 100_000 && rule.Count > 100_000 ? null : entry;
        if (skip >= rule.Count) return null;
        var copy = entry.Copy<Entry>()!;
        var duration = entry.EffectiveDuration;
        copy.DtStart = new CalDateTime(entry.DtStart.Value.AddSeconds(skip * step), entry.DtStart.TzId);
        if (entry.DtEnd != null) copy.DtEnd = copy.DtStart.Add(duration);
        if (rule.Count != null) copy.RecurrenceRule!.Count = rule.Count - (int)skip;
        return copy;
    }
}
