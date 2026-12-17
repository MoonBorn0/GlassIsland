using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class ClaudeActivityTests
{
    static readonly DateTime T0 = new(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);

    static string Line(string id, int output) =>
        "{\"type\":\"assistant\",\"message\":{\"id\":\"" + id + "\",\"usage\":{\"input_tokens\":1,\"output_tokens\":" + output + "}}}";

    [Fact]
    public void Accumulator_DedupesAcrossAppends()
    {
        var acc = new TranscriptAccumulator();
        acc.Add(Line("a", 10));
        acc.Add(Line("a", 10));
        acc.Add(Line("b", 5));
        Assert.Equal(new TokenUsage(2, 15, 0, 0), acc.Usage);
    }

    [Fact]
    public void Tracker_RecentWrite_IsRunningWithTokens()
    {
        var t = new ClaudeActivityTracker();
        var s = t.Update(new[] { new ClaudeSession(T0.AddSeconds(-3), false, 4200) }, T0);
        Assert.NotNull(s);
        Assert.Equal(AiState.Running, s!.State);
        Assert.Equal("Claude", s.Source);
        Assert.Equal("Claude çalışıyor", s.Text);
        Assert.Equal(4200, s.Tokens);
        Assert.True(t.IsRunning);
    }

    [Fact]
    public void Tracker_GoesDoneOnceAfterFifteenQuietSeconds()
    {
        var t = new ClaudeActivityTracker();
        t.Update(new[] { new ClaudeSession(T0, false, 100) }, T0);
        Assert.Equal(AiState.Running, t.Update(new[] { new ClaudeSession(T0, false, 100) }, T0.AddSeconds(14.9))!.State);
        var done = t.Update(new[] { new ClaudeSession(T0, false, 100) }, T0.AddSeconds(15));
        Assert.Equal(AiState.Done, done!.State);
        Assert.Equal("Claude bitti", done.Text);
        Assert.Equal(T0.AddSeconds(15), done.UpdatedAt);
        Assert.Null(t.Update(new[] { new ClaudeSession(T0, false, 100) }, T0.AddSeconds(20)));
        Assert.False(t.IsRunning);
    }

    [Fact]
    public void Tracker_OldOrMissingFile_AtStartup_ShowsNothing()
    {
        var t = new ClaudeActivityTracker();
        Assert.Null(t.Update(Array.Empty<ClaudeSession>(), T0));
        Assert.Null(t.Update(new[] { new ClaudeSession(T0.AddMinutes(-10), true, 500) }, T0));
    }
}
