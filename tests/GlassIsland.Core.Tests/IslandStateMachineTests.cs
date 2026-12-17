using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class IslandStateMachineTests
{
    static readonly DateTime T0 = new(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
    static AiStatus Ai(AiState s, DateTime at) => new("Claude", s, "", 100, at);

    [Fact]
    public void Empty_IsIdle() => Assert.Equal(IslandViewKind.Idle, new IslandStateMachine().Current(T0).Kind);

    [Fact]
    public void Media_ShowsMediaEvenWhenPaused()
    {
        var m = new IslandStateMachine();
        m.SetMedia(new MediaInfo("Şarkı", "Sanatçı", false));
        var v = m.Current(T0);
        Assert.Equal(IslandViewKind.Media, v.Kind);
        Assert.Equal("Şarkı", v.Media!.Title);
        m.SetMedia(null);
        Assert.Equal(IslandViewKind.Idle, m.Current(T0).Kind);
    }

    [Fact]
    public void AiRunning_BeatsMedia()
    {
        var m = new IslandStateMachine();
        m.SetMedia(new MediaInfo("a", "b", true));
        m.SetAi(Ai(AiState.Running, T0));
        Assert.Equal(IslandViewKind.Ai, m.Current(T0.AddMinutes(5)).Kind);
    }

    [Fact]
    public void AiDone_DisappearsAfterFiveSeconds()
    {
        var m = new IslandStateMachine();
        m.SetMedia(new MediaInfo("a", "b", true));
        m.SetAi(Ai(AiState.Done, T0));
        Assert.Equal(IslandViewKind.Ai, m.Current(T0.AddSeconds(4.9)).Kind);
        Assert.Equal(IslandViewKind.Media, m.Current(T0.AddSeconds(5)).Kind);
    }

    [Fact]
    public void Level_BeatsEverything_ForTwoSeconds()
    {
        var m = new IslandStateMachine();
        m.SetAi(Ai(AiState.Running, T0));
        m.ShowBattery(80, true, T0);
        m.ShowLevel(LevelKind.Volume, 0.4, T0);
        var v = m.Current(T0.AddSeconds(1));
        Assert.Equal(IslandViewKind.Level, v.Kind);
        Assert.Equal(LevelKind.Volume, v.Level);
        Assert.Equal(0.4, v.Value);
        Assert.Equal(IslandViewKind.Battery, m.Current(T0.AddSeconds(2)).Kind);
    }

    [Fact]
    public void Battery_ShowsForThreeSeconds()
    {
        var m = new IslandStateMachine();
        m.ShowBattery(55, true, T0);
        var v = m.Current(T0.AddSeconds(2.9));
        Assert.Equal(IslandViewKind.Battery, v.Kind);
        Assert.Equal(55, v.Value);
        Assert.True(v.Charging);
        Assert.Equal(IslandViewKind.Idle, m.Current(T0.AddSeconds(3)).Kind);
    }

    [Fact]
    public void LevelValue_IsClamped()
    {
        var m = new IslandStateMachine();
        m.ShowLevel(LevelKind.Brightness, 1.7, T0);
        Assert.Equal(1.0, m.Current(T0).Value);
    }

    [Theory]
    [InlineData(IslandViewKind.Idle, false, 36, 6)]
    [InlineData(IslandViewKind.Idle, true, 340, 100)]
    [InlineData(IslandViewKind.Media, false, 300, 40)]
    [InlineData(IslandViewKind.Media, true, 340, 120)]
    [InlineData(IslandViewKind.Ai, false, 300, 40)]
    [InlineData(IslandViewKind.Ai, true, 340, 80)]
    [InlineData(IslandViewKind.Level, true, 300, 40)]
    [InlineData(IslandViewKind.Battery, false, 220, 40)]
    public void Layout_SizeTable(IslandViewKind kind, bool hovered, double w, double h) =>
        Assert.Equal((w, h), IslandLayout.SizeFor(kind, hovered));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 40)]
    [InlineData(2, 72)]
    [InlineData(3, 102)]
    [InlineData(4, 102)]
    public void Layout_LimitsBubbleWidth(int count, double expectedWidth) =>
        Assert.Equal(expectedWidth, IslandLayout.LimitsBubbleWidth(count));

    [Fact]
    public void Layout_BubbleWidthFor_MatchesSecondaryKind()
    {
        var win = new LimitWindow(20, T0.AddHours(2));
        var l1 = new SourceLimits("Claude", win, null, T0);
        var l2 = new SourceLimits("Codex", win, null, T0);
        var l3 = new SourceLimits("Gemini", win, null, T0);

        Assert.Equal(0, IslandLayout.BubbleWidthFor(null));
        Assert.Equal(40, IslandLayout.BubbleWidthFor(new IslandSecondary(Media: new MediaInfo("a", "b", true))));
        Assert.Equal(40, IslandLayout.BubbleWidthFor(new IslandSecondary(Ai: Ai(AiState.Running, T0))));
        Assert.Equal(40, IslandLayout.BubbleWidthFor(new IslandSecondary(Limits: new[] { l1 })));
        Assert.Equal(72, IslandLayout.BubbleWidthFor(new IslandSecondary(Limits: new[] { l1, l2 })));
        Assert.Equal(102, IslandLayout.BubbleWidthFor(new IslandSecondary(Limits: new[] { l1, l2, l3 })));
        Assert.Equal(0, IslandLayout.BubbleWidthFor(new IslandSecondary(Limits: Array.Empty<SourceLimits>())));
    }
}
