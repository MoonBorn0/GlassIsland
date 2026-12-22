using GlassIsland.Core;
using Xunit;

namespace GlassIsland.Core.Tests;

public class CalendarFeedTests
{
    static readonly DateTime First = new(2026, 6, 1);

    static CalendarFeed Feed(params string[] entries)
    {
        var events = entries.Select(e => $"BEGIN:VEVENT\n{e}\nEND:VEVENT");
        return CalendarFeed.Parse($"BEGIN:VCALENDAR\nVERSION:2.0\n{string.Join("\n", events)}\nEND:VCALENDAR")!;
    }

    [Fact]
    public void ConvertsUtcAndSummerTimeButKeepsFloatingTime()
    {
        var feed = Feed("UID:a\nDTSTART:20260601T120000Z\nDTEND:20260601T130000Z\nLOCATION:Ofis",
            "UID:b\nDTSTART;TZID=America/New_York:20260601T090000\nSUMMARY:Yaz",
            "UID:c\nDTSTART:20260601T110000\nSUMMARY:Yerel");
        var zone = TimeZoneInfo.CreateCustomTimeZone("Test", TimeSpan.FromHours(3), "Test", "Test");
        var events = feed.Events(First, First.AddDays(1), zone);
        Assert.Equal(new[] { 11, 15, 16 }, events.Select(e => e.Start.Hour));
        Assert.Equal(new CalendarEvent("(başlıksız)", First.AddHours(15), First.AddHours(16), false, "Ofis"), events[1]);
    }

    [Fact]
    public void AllDayDatesStayLocalAndEndIsExclusive()
    {
        var feed = Feed("UID:a\nDTSTART:20260601T000000",
            "UID:b\nDTSTART;VALUE=DATE:20260601\nDTEND;VALUE=DATE:20260604",
            "UID:c\nDTSTART;VALUE=DATE:20260602");
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/Los_Angeles");
        var events = feed.Events(First, First.AddDays(1), zone);
        Assert.Equal(2, events.Count);
        Assert.True(events[0].AllDay);
        Assert.Equal(First, events[0].Start);
        Assert.Equal(First.AddDays(3), events[0].End);
        Assert.Equal(2, feed.Events(First.AddDays(1), First.AddDays(2), zone).Count);
        Assert.Empty(feed.Events(First.AddDays(3), First.AddDays(4), zone));
    }

    [Fact]
    public void WeeklyExceptionsReplaceOriginals()
    {
        var feed = Feed("UID:w\nDTSTART:20260601T090000Z\nRRULE:FREQ=WEEKLY\nEXDATE:20260608T090000Z",
            "UID:w\nRECURRENCE-ID:20260615T090000Z\nDTSTART:20260616T090000Z\nSUMMARY:Taşındı",
            "UID:w\nRECURRENCE-ID:20260622T090000Z\nDTSTART:20260622T090000Z\nSTATUS:CANCELLED",
            "UID:x\nDTSTART:20260612T090000Z\nSTATUS:CANCELLED");
        var events = feed.Events(First, First.AddDays(28), TimeZoneInfo.Utc);
        Assert.Equal(new[] { 1, 16 }, events.Select(e => e.Start.Day));
        Assert.Equal("Taşındı", events[1].Title);
    }

    [Fact]
    public void RejectsGarbageAndSkipsMissingStart()
    {
        Assert.Null(CalendarFeed.Parse("bozuk"));
        Assert.Null(CalendarFeed.Parse(""));
        var feed = Feed("UID:bad", "UID:ok\nDTSTART:20260601T080000");
        Assert.Single(feed.Events(First, First.AddDays(1), TimeZoneInfo.Utc));
    }

    [Fact]
    public void InvalidRuleDoesNotHideValidSibling()
    {
        var feed = Feed("UID:bad\nDTSTART:20260601T080000\nRRULE:FREQ=BAD",
            "UID:ok\nDTSTART:20260601T090000\nSUMMARY:Toplantı");
        Assert.Equal("Toplantı", Assert.Single(feed.Events(First, First.AddDays(1), TimeZoneInfo.Utc)).Title);
    }

    [Fact]
    public void WindowUsesLocalMidnightAndKeepsOverlappingEvents()
    {
        var feed = Feed("UID:a\nDTSTART:20260531T203000Z\nDTEND:20260531T213000Z",
            "UID:b\nDTSTART:20260531T220000Z", "UID:c\nDTSTART:20260601T210000Z");
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
        var events = feed.Events(First, First.AddDays(1), zone);
        Assert.Equal(new[] { First.AddMinutes(-30), First.AddHours(1) }, events.Select(e => e.Start));
    }

    [Fact]
    public void SkippingPastDoesNotRestartCountOrChangeLaterQueries()
    {
        var feed = Feed("UID:s\nDTSTART:20260531T235950Z\nRRULE:FREQ=SECONDLY;COUNT=15");
        Assert.Equal(5, feed.Events(First, First.AddDays(1), TimeZoneInfo.Utc).Count);
        Assert.Equal(15, feed.Events(First.AddMinutes(-1), First.AddDays(1), TimeZoneInfo.Utc).Count);
    }

    [Fact]
    public void FiniteRuleCountsMatchingOccurrences()
    {
        var feed = Feed("UID:s\nDTSTART:20260531T235700Z\nRRULE:FREQ=MINUTELY;BYSECOND=0,30;COUNT=10");
        Assert.Equal(4, feed.Events(First, First.AddDays(1), TimeZoneInfo.Utc).Count);
    }

    [Fact]
    public void EndlessExclusionDoesNotBlockOtherEvents()
    {
        var feed = Feed("UID:s\nDTSTART:20260601T000000Z\nRRULE:FREQ=SECONDLY\nEXRULE:FREQ=SECONDLY",
            "UID:ok\nDTSTART:20260601T100000Z");
        Assert.Single(feed.Events(First, First.AddDays(1), TimeZoneInfo.Utc));
    }

    [Fact]
    public void EndlessSecondlyRuleIsBoundedAndStartsInWindow()
    {
        var feed = Feed("UID:s\nDTSTART:20000101T000000Z\nRRULE:FREQ=SECONDLY");
        var events = feed.Events(First, First.AddDays(30), TimeZoneInfo.Utc);
        Assert.Equal(1000, events.Count);
        Assert.Equal(First, events[0].Start);
        Assert.Equal(First.AddSeconds(999), events[^1].Start);
    }

    [Fact]
    public void GridStartsOnMondayAndIncludesSixWeeks()
    {
        var days = MonthGrid.Build(2026, 12);
        Assert.Equal(Enumerable.Range(0, 42).Select(i => new DateOnly(2026, 11, 30).AddDays(i)), days);
        Assert.Equal(new DateOnly(2026, 6, 1), MonthGrid.Build(2026, 6)[0]);
    }
}
