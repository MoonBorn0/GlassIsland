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
    [InlineData(IslandViewKind.Idle, false, false, 150, 32)]
    [InlineData(IslandViewKind.Idle, false, true, 56, 6)]
    [InlineData(IslandViewKind.Idle, true, true, 460, 196)]
    [InlineData(IslandViewKind.Media, false, false, 300, 40)]
    [InlineData(IslandViewKind.Media, false, true, 300, 40)]
    [InlineData(IslandViewKind.Ai, true, false, 460, 196)]
    [InlineData(IslandViewKind.Level, false, false, 300, 40)]
    [InlineData(IslandViewKind.Level, true, false, 460, 196)]
    [InlineData(IslandViewKind.Battery, false, false, 220, 40)]
    [InlineData(IslandViewKind.LimitAlert, true, false, 340, 40)]
    public void Layout_SizeTable(IslandViewKind kind, bool hovered, bool fullscreen, double w, double h) =>
        Assert.Equal((w, h), IslandLayout.SizeFor(new IslandView(kind), hovered, fullscreen));

    [Fact]
    public void Layout_SecondaryWidensOnlyClosedNotch()
    {
        var view = new IslandView(IslandViewKind.Ai, Secondary: new IslandSecondary(Media: new MediaInfo("a", "b", true)));
        Assert.Equal((334.0, 40.0), IslandLayout.SizeFor(view, false, false));
        Assert.Equal((460.0, 196.0), IslandLayout.SizeFor(view, true, false));
    }

    [Theory]
    [InlineData(IslandViewKind.Media, IslandPage.Ai, IslandPage.Media)]
    [InlineData(IslandViewKind.Ai, IslandPage.Media, IslandPage.Ai)]
    [InlineData(IslandViewKind.Idle, IslandPage.Controls, IslandPage.Controls)]
    public void Layout_PanelOpensOnRelevantPage(IslandViewKind kind, IslandPage last, IslandPage expected) =>
        Assert.Equal(expected, IslandLayout.PageFor(kind, last, Enum.GetValues<IslandPage>()));

    [Theory]
    [InlineData(IslandPage.Media, 1, false, IslandPage.Ai)]
    [InlineData(IslandPage.Ai, 1, false, IslandPage.Controls)]
    [InlineData(IslandPage.Controls, 1, false, IslandPage.Controls)]
    [InlineData(IslandPage.Controls, 1, true, IslandPage.Sound)]
    [InlineData(IslandPage.Timer, 1, true, IslandPage.Timer)]
    [InlineData(IslandPage.Timer, -1, false, IslandPage.Controls)]
    [InlineData(IslandPage.Media, -1, false, IslandPage.Media)]
    public void Layout_WheelStaysOnVisibleTabs(IslandPage page, int step, bool expanded, IslandPage expected) =>
        Assert.Equal(expected, IslandLayout.StepPage(page, step, expanded, Enum.GetValues<IslandPage>()));

    [Theory]
    [InlineData(0, 0, 1920, 1080, true)]
    [InlineData(-8, -8, 1928, 1088, true)]
    [InlineData(0, 0, 1920, 1040, false)]
    [InlineData(1, 0, 1920, 1080, false)]
    [InlineData(0, 1, 1920, 1080, false)]
    [InlineData(0, 0, 1919, 1080, false)]
    public void Fullscreen_RequiresAllFourEdges(int left, int top, int right, int bottom, bool expected) =>
        Assert.Equal(expected, IslandLayout.CoversMonitor((left, top, right, bottom), (0, 0, 1920, 1080)));

    [Fact]
    public void Fullscreen_UsesMonitorOrigin()
    {
        var monitor = (-1920, -120, 0, 960);
        Assert.True(IslandLayout.CoversMonitor(monitor, monitor));
        Assert.False(IslandLayout.CoversMonitor((0, 0, 1920, 1080), monitor));
        Assert.False(IslandLayout.CoversMonitor(monitor, default));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Media_KeepsLimitsAndUsageWithoutSecondary(bool playing)
    {
        var m = new IslandStateMachine();
        m.SetMedia(new MediaInfo("Video", "Kanal", playing));
        m.SetLimits(new SourceLimits("Codex", new LimitWindow(20, T0.AddHours(3)), null, T0));
        m.SetUsage(new SourceUsage("Gemini", new(100, null), new(100, null), new(100, null), T0));

        var view = m.Current(T0);
        Assert.Equal(IslandViewKind.Media, view.Kind);
        Assert.Null(view.Secondary);
        Assert.Equal("Codex", Assert.Single(view.Limits!).Source);
        Assert.Equal("Gemini", Assert.Single(view.Usage!).Source);
    }

    [Fact]
    public void MediaBubbleClick_SwapsMediaToFront_AndBack()
    {
        var m = new IslandStateMachine();
        m.SetMedia(new MediaInfo("Şarkı", "Sanatçı", true), T0);
        m.SetAi(new AiStatus("Claude", AiState.Running, "", null, T0), T0);
        Assert.Equal(IslandViewKind.Ai, m.Current(T0).Kind);

        m.BringMediaToFront(T0);
        var v = m.Current(T0);
        Assert.Equal(IslandViewKind.Media, v.Kind);
        Assert.Equal("Claude", v.Secondary?.Ai?.Source);

        m.BringAiToFront(T0);
        v = m.Current(T0);
        Assert.Equal(IslandViewKind.Ai, v.Kind);
        Assert.Equal("Şarkı", v.Secondary?.Media?.Title);
    }

    [Fact]
    public void MediaInFront_YieldsToAiWaitingForApproval()
    {
        var m = new IslandStateMachine();
        m.SetMedia(new MediaInfo("Şarkı", "Sanatçı", true), T0);
        m.SetAi(new AiStatus("Claude", AiState.Running, "", null, T0), T0);
        m.BringMediaToFront(T0);
        m.SetAi(new AiStatus("Claude", AiState.Waiting, "", null, T0), T0);
        Assert.Equal(IslandViewKind.Ai, m.Current(T0).Kind);
    }

    [Fact]
    public void MediaInFront_ResetsWhenAiGoesAway()
    {
        var m = new IslandStateMachine();
        m.SetMedia(new MediaInfo("Şarkı", "Sanatçı", true), T0);
        m.SetAi(new AiStatus("Claude", AiState.Done, "", null, T0), T0);
        m.BringMediaToFront(T0);
        var later = T0 + IslandStateMachine.AiFinishedDuration + TimeSpan.FromSeconds(1);
        Assert.Equal(IslandViewKind.Media, m.Current(later).Kind);
        m.SetAi(new AiStatus("Claude", AiState.Running, "", null, later), later);
        Assert.Equal(IslandViewKind.Ai, m.Current(later).Kind);
    }
}
