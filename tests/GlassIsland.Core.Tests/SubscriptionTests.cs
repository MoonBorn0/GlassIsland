using System.Text.Json.Nodes;
using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class SubscriptionTests
{
    static readonly DateTime FiveReset = DateTimeOffset.FromUnixTimeSeconds(1797556075).UtcDateTime;
    static readonly DateTime WeekReset = DateTimeOffset.FromUnixTimeSeconds(1798033256).UtcDateTime;
    static readonly DateTime Now = FiveReset.AddMinutes(-192);

    [Fact]
    public void CodexUsesDurationAndLineTimestamp()
    {
        var log = new CodexTranscript();
        log.Add("""
            {"timestamp":"2026-12-17T13:00:00+03:00","type":"event_msg","payload":{"type":"token_count","info":{"total_token_usage":{"input_tokens":15,"cached_input_tokens":5,"output_tokens":2}},"rate_limits":{"limit_id":"codex","limit_name":null,"primary":{"used_percent":23.0,"window_minutes":10080,"resets_at":1798033256},"secondary":{"used_percent":7.5,"window_minutes":300,"resets_at":1797556075},"credits":{},"plan_type":"plus"}}}
            """);
        log.Add("""
            {"timestamp":"2026-12-17T10:00:01Z","type":"event_msg","payload":{"type":"token_count","info":null,"rate_limits":{"limit_id":"premium","primary":null,"secondary":{"used_percent":10,"window_minutes":60,"resets_at":1797556075}}}}
            """);
        Assert.Equal(12, log.Tokens);
        Assert.Equal(new SourceLimits("Codex", new(7.5, FiveReset), new(23, WeekReset),
            new DateTime(2026, 12, 17, 10, 0, 0, DateTimeKind.Utc)), log.Limits);
        Assert.Equal(DateTimeKind.Utc, log.Limits!.FiveHour!.ResetsAtUtc.Kind);
    }

    [Fact]
    public void CodexReadsLatestWindowWithoutActivity()
    {
        var file = new TranscriptFile<CodexTranscript>();
        using var stream = new MemoryStream();
        void Append(int percent)
        {
            var line = """
                {"timestamp":"2026-12-17T10:00:0{n}Z","type":"event_msg","payload":{"type":"token_count","rate_limits":{"primary":null,"secondary":{"used_percent":{n},"window_minutes":10080,"resets_at":1798033256}}}}
                """;
            stream.Write(System.Text.Encoding.UTF8.GetBytes(line.Replace("{n}", percent.ToString()) + "\n"));
            file.Poll(stream);
        }
        Append(1);
        Assert.Equal(1, file.Data.Limits!.Week!.UsedPercent);
        Append(2);
        Assert.Null(file.Data.State);
        Assert.Null(file.Data.Limits!.FiveHour);
        Assert.Equal(new LimitWindow(2, WeekReset), file.Data.Limits.Week);
    }

    [Fact]
    public void ClaudeReturnsSummaryAndBothWindows()
    {
        var line = ClaudeStatusLine.Parse("""
            {"model":{"display_name":"Opus"},"rate_limits":{"five_hour":{"used_percentage":49.0,"resets_at":1797556075},"seven_day":{"used_percentage":12.0,"resets_at":1798033256}}}
            """, Now, out var limits);
        Assert.Equal(new SourceLimits("Claude", new(49, FiveReset), new(12, WeekReset), Now), limits);
        Assert.Equal("Claude 5 sa %49 (3 sa 12 dk) · Hafta %12", line);
    }

    [Fact]
    public void ClaudeSkipsInvalidWindow()
    {
        var line = ClaudeStatusLine.Parse("""
            {"rate_limits":{"five_hour":{"used_percentage":49,"resets_at":9999999999999},"seven_day":{"used_percentage":0,"resets_at":1798033256}}}
            """, Now, out var limits);
        Assert.Equal(new SourceLimits("Claude", null, new(0, WeekReset), Now), limits);
        Assert.Equal("Claude Hafta %0", line);
    }

    [Theory]
    [InlineData("""{"model":{"display_name":"Claude\r\nOpus"},"rate_limits":{"five_hour":null}}""", "Claude Opus")]
    [InlineData("{}", "")]
    [InlineData("{", "")]
    public void ClaudeFallsBackToOneLine(string json, string expected)
    {
        Assert.Equal(expected, ClaudeStatusLine.Parse(json, Now, out var limits));
        Assert.Null(limits);
    }

    [Fact]
    public void UpgradeAddsOnlyStatusLine()
    {
        var settings = JsonNode.Parse(ClaudeHookInstaller.Install(null, "k"))!.AsObject();
        settings.Remove("statusLine");
        var old = settings.ToJsonString();
        Assert.False(ClaudeHookInstaller.IsInstalled(old, "k"));
        var updated = ClaudeHookInstaller.Install(old, "k", out var kept);
        Assert.False(kept);
        Assert.True(ClaudeHookInstaller.IsInstalled(updated, "k"));
        var root = JsonNode.Parse(updated)!;
        Assert.True(JsonNode.DeepEquals(settings["hooks"], root["hooks"]));
        Assert.True(JsonNode.DeepEquals(root["statusLine"], JsonNode.Parse("""
            {"type":"command","command":"curl -s -m 2 -X POST --data-binary @- http://localhost:47821/claude-statusline || exit 0","padding":0}
            """)));
        Assert.Equal(updated, ClaudeHookInstaller.Install(updated, "k", out kept));
        Assert.False(kept);
        Assert.Equal("{}", ClaudeHookInstaller.Uninstall(updated));
    }

    [Fact]
    public void ForeignStatusLineSurvivesInstallAndUninstall()
    {
        const string original = """{"statusLine":{"type":"command","command":"echo iş && echo tamam","padding":2}}""";
        var result = ClaudeHookInstaller.Install(original, "k", out var kept);
        Assert.True(kept);
        Assert.Contains("iş && echo tamam", result);
        Assert.True(ClaudeHookInstaller.IsInstalled(result, "k"));
        Assert.Equal(result, ClaudeHookInstaller.Install(result, "k"));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(original), JsonNode.Parse(ClaudeHookInstaller.Uninstall(result))));
    }
}
