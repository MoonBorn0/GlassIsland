using System.Text;
using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class DailyUsageTests
{
    static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("UTC+3", TimeSpan.FromHours(3), "UTC+3", "UTC+3");
    static readonly DateTime Now = new(2026, 12, 18, 12, 0, 0);

    [Fact]
    public void Claude_DeduplicatesAndPricesBothCacheDurations()
    {
        const string line = """{"timestamp":"2026-12-17T21:00:00Z","type":"assistant","message":{"id":"a","model":"claude-sonnet-4-6","usage":{"input_tokens":10,"output_tokens":5,"cache_creation_input_tokens":7,"cache_read_input_tokens":100,"cache_creation":{"ephemeral_5m_input_tokens":3,"ephemeral_1h_input_tokens":4}}}}""";
        var first = new ClaudeDailyUsage(Zone);
        first.Add(line);
        first.Add(line);
        var second = new ClaudeDailyUsage(Zone);
        second.Add(line);
        second.Add("""{"timestamp":"2026-12-18T00:00:00Z","type":"assistant","message":{"id":"b","model":"claude-sonnet-4-6","usage":{"cache_creation_input_tokens":2}}}""");
        second.Add("""{"timestamp":"2026-12-18T00:00:00Z","type":"assistant","message":{"id":"c","model":"unknown","usage":{"input_tokens":9}}}""");
        var result = DailyUsage.Summary("Claude", [first, second], Now);
        Assert.Equal(new PeriodUsage(33, (30m + 75m + 11.25m + 24m + 30m + 7.5m) / 1000000m), result.Today);
        Assert.Equal(result.Today, result.Month);
    }

    [Fact]
    public void Claude_UnpricedMessagesHaveNoCost()
    {
        var file = new ClaudeDailyUsage(Zone);
        file.Add("""{"timestamp":"2026-12-18T00:00:00Z","type":"assistant","message":{"model":"<synthetic>","usage":{"input_tokens":2}}}""");
        file.Add("""{"timestamp":"2026-12-18T00:00:00Z","type":"assistant","message":{"usage":{"output_tokens":4}}}""");
        Assert.Equal(new PeriodUsage(6, null), Assert.Single(file.Days).Value);
    }

    [Fact]
    public void Codex_UsesEachFilesPreviousTotalAcrossMidnight()
    {
        var file = new CodexDailyUsage(Zone);
        file.Add("""{"timestamp":"2026-12-17T20:59:59Z","type":"event_msg","payload":{"type":"token_count","info":{"total_token_usage":{"input_tokens":100,"cached_input_tokens":70,"output_tokens":5}}}}""");
        file.Add("""{"timestamp":"2026-12-17T21:00:00Z","type":"event_msg","payload":{"type":"token_count","info":null}}""");
        const string line = """{"timestamp":"2026-12-17T21:00:01Z","type":"event_msg","payload":{"type":"token_count","info":{"total_token_usage":{"input_tokens":120,"cached_input_tokens":80,"output_tokens":7}}}}""";
        file.Add(line);
        file.Add(line);
        var other = new CodexDailyUsage(Zone);
        other.Add(line);
        var result = DailyUsage.Summary("Codex", [file, other], Now);
        Assert.Equal(new PeriodUsage(59, null), result.Today);
        Assert.Equal(new PeriodUsage(94, null), result.Week);
    }

    [Fact]
    public void Gemini_LocalCalendarBoundariesIncludeToday()
    {
        var file = new GeminiDailyUsage(Zone);
        foreach (int age in new[] { -1, 0, 6, 7, 29, 30 })
        {
            var stamp = Now.Date.AddDays(-age).AddHours(-3).ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture);
            file.Add($$"""{"type":"PLANNER_RESPONSE","created_at":"{{stamp}}","input_tokens":10,"output_tokens":2}""");
        }
        file.Add("""{"type":"PLANNER_RESPONSE","created_at":null}""");
        file.Add("""{"type":"PLANNER_RESPONSE",""");
        var result = DailyUsage.Summary("Gemini", [file], Now);
        Assert.Equal(new PeriodUsage(12, null), result.Today);
        Assert.Equal(new PeriodUsage(24, null), result.Week);
        Assert.Equal(new PeriodUsage(48, null), result.Month);
    }

    [Fact]
    public void IncrementalReader_HandlesSplitLinesAppendAndTruncation()
    {
        var reader = new TranscriptFile<GeminiDailyUsage>();
        const string line = """{"type":"PLANNER_RESPONSE","created_at":"2026-12-17T21:00:00Z","input_tokens":4}""";
        void Poll(string text) => reader.Poll(new MemoryStream(Encoding.UTF8.GetBytes(text)), new byte[13]);
        Poll(line + "\r\n" + line);
        Assert.Equal(4, Assert.Single(reader.Data.Days).Value.Tokens);
        Poll(line + "\r\n" + line + "\n");
        Assert.Equal(8, Assert.Single(reader.Data.Days).Value.Tokens);
        Poll(line + "\n");
        Assert.Equal(4, Assert.Single(reader.Data.Days).Value.Tokens);
    }

    [Fact]
    public void Cpu_KernelIncludesIdleAndNeedsIncreasingCounters()
    {
        var start = new CpuTimes(40, 100, 30);
        Assert.Equal(70d, new CpuTimes(70, 160, 70).PercentSince(start));
        Assert.Equal(0d, new CpuTimes(50, 110, 30).PercentSince(start));
        Assert.Null(start.PercentSince(start));
        Assert.Null(new CpuTimes(0, 1, 2).PercentSince(start));
    }
}
