using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class SecondaryAndWaitingTests
{
    static readonly DateTime T0 = new(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
    static AiStatus Ai(string src, AiState s, DateTime at) => new(src, s, "", null, at);

    [Fact]
    public void Waiting_BeatsNewerRunning()
    {
        var m = new IslandStateMachine();
        m.SetAi(Ai("Claude", AiState.Waiting, T0));
        m.SetAi(Ai("Codex", AiState.Running, T0.AddSeconds(30)));
        var v = m.Current(T0.AddMinutes(1));
        Assert.Equal("Claude", v.Ai!.Source);
        Assert.Equal(AiState.Waiting, v.Ai.State);
        Assert.Equal("Codex", v.Secondary!.Ai!.Source);
    }

    [Fact]
    public void Waiting_TimesOutLikeRunning()
    {
        var m = new IslandStateMachine();
        m.SetAi(Ai("Claude", AiState.Waiting, T0));
        Assert.Equal(IslandViewKind.Ai, m.Current(T0.AddMinutes(9)).Kind);
        Assert.Equal(IslandViewKind.Idle, m.Current(T0.AddMinutes(10)).Kind);
    }

    [Fact]
    public void Ai_WithPlayingMusic_ShowsMusicBubble()
    {
        var m = new IslandStateMachine();
        m.SetMedia(new MediaInfo("Şarkı", "Sanatçı", true));
        m.SetAi(Ai("Claude", AiState.Running, T0));
        var v = m.Current(T0);
        Assert.Equal(IslandViewKind.Ai, v.Kind);
        Assert.Equal("Şarkı", v.Secondary!.Media!.Title);
        Assert.Null(v.Secondary.Ai);
    }

    [Fact]
    public void PausedMusic_NoBubble()
    {
        var m = new IslandStateMachine();
        m.SetMedia(new MediaInfo("Şarkı", "Sanatçı", false));
        m.SetAi(Ai("Claude", AiState.Running, T0));
        Assert.Null(m.Current(T0).Secondary);
    }

    [Fact]
    public void FinishedOtherSource_NotABubble_MusicInstead()
    {
        var m = new IslandStateMachine();
        m.SetMedia(new MediaInfo("Şarkı", "Sanatçı", true));
        m.SetAi(Ai("Claude", AiState.Running, T0));
        m.SetAi(Ai("Codex", AiState.Done, T0));
        var v = m.Current(T0.AddSeconds(1));
        Assert.Equal("Claude", v.Ai!.Source);
        Assert.NotNull(v.Secondary!.Media);
    }

    [Fact]
    public void MediaOnly_NoBubble()
    {
        var m = new IslandStateMachine();
        m.SetMedia(new MediaInfo("a", "b", true));
        Assert.Null(m.Current(T0).Secondary);
    }

    [Fact]
    public void Parse_AcceptsWaiting()
    {
        Assert.True(AiStatus.TryParse("{\"state\":\"waiting\",\"source\":\"X\"}", T0, out var s));
        Assert.Equal(AiState.Waiting, s!.State);
    }
}
