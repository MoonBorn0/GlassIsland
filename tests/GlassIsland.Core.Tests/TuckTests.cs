using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class TuckTests
{
    static readonly DateTime T0 = new(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);
    static AiStatus Ai(AiState s) => new("Claude", s, "", null, T0);

    [Fact]
    public void Media_ShowsFiveSecondsThenTucks()
    {
        var m = new IslandStateMachine();
        m.SetMedia(new MediaInfo("Şarkı", "Sanatçı", true), T0);
        Assert.False(m.Current(T0.AddSeconds(4)).Tucked);
        Assert.True(m.Current(T0.AddSeconds(6)).Tucked);
    }

    [Fact]
    public void Media_NewTrackOrResume_PeeksAgain_SameTrackDoesNot()
    {
        var m = new IslandStateMachine();
        m.SetMedia(new MediaInfo("A", "x", true), T0);
        m.SetMedia(new MediaInfo("A", "x", true), T0.AddSeconds(10));
        Assert.True(m.Current(T0.AddSeconds(11)).Tucked);
        m.SetMedia(new MediaInfo("B", "x", true), T0.AddSeconds(20));
        Assert.False(m.Current(T0.AddSeconds(21)).Tucked);
        m.SetMedia(new MediaInfo("B", "x", false), T0.AddSeconds(30));
        m.SetMedia(new MediaInfo("B", "x", true), T0.AddSeconds(40));
        Assert.False(m.Current(T0.AddSeconds(41)).Tucked);
    }

    [Fact]
    public void Ai_RunningTucks_WaitingNever()
    {
        var m = new IslandStateMachine();
        m.SetAi(Ai(AiState.Running), T0);
        Assert.False(m.Current(T0.AddSeconds(2)).Tucked);
        Assert.True(m.Current(T0.AddSeconds(6)).Tucked);
        m.SetAi(Ai(AiState.Waiting) with { UpdatedAt = T0.AddSeconds(7) }, T0.AddSeconds(7));
        Assert.False(m.Current(T0.AddSeconds(30)).Tucked);
    }

    [Fact]
    public void Idle_NotTucked() => Assert.False(new IslandStateMachine().Current(T0).Tucked);
}
