using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class MediaLimitsBubbleTests
{
    static readonly DateTime T0 = new(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
    static SourceLimits Codex(double used) => new("Codex", new LimitWindow(used, T0.AddHours(3)), null, T0);

    [Fact]
    public void Media_WithLimits_ShowsLimitsBubble()
    {
        var m = new IslandStateMachine();
        m.SetMedia(new MediaInfo("Video", "Kanal", true));
        m.SetLimits(Codex(20));
        var v = m.Current(T0);
        Assert.Equal(IslandViewKind.Media, v.Kind);
        Assert.Equal("Codex", Assert.Single(v.Secondary!.Limits!).Source);
        Assert.Null(v.Secondary.Media);
        Assert.Null(v.Secondary.Ai);
    }

    [Fact]
    public void PausedMedia_StillShowsLimits() 
    {
        var m = new IslandStateMachine();
        m.SetMedia(new MediaInfo("Video", "Kanal", false));
        m.SetLimits(Codex(20));
        Assert.NotNull(m.Current(T0).Secondary!.Limits);
    }

    [Fact]
    public void Media_WithoutLiveLimits_NoBubble()
    {
        var m = new IslandStateMachine();
        m.SetMedia(new MediaInfo("Video", "Kanal", true));
        m.SetLimits(Codex(20));
        Assert.Null(m.Current(T0.AddHours(4)).Secondary);
    }

    [Fact]
    public void Ai_KeepsItsOwnBubble()
    {
        var m = new IslandStateMachine();
        m.SetMedia(new MediaInfo("Video", "Kanal", true));
        m.SetLimits(Codex(20));
        m.SetAi(new AiStatus("Claude", AiState.Running, "", null, T0));
        var v = m.Current(T0);
        Assert.Equal(IslandViewKind.Ai, v.Kind);
        Assert.NotNull(v.Secondary!.Media);
        Assert.Null(v.Secondary.Limits);
    }

    [Theory]
    [InlineData(20, 80)]
    [InlineData(104, 0)]
    [InlineData(-5, 100)]
    public void Remaining(double used, double remaining) =>
        Assert.Equal(remaining, new LimitWindow(used, T0).RemainingPercent);
}
