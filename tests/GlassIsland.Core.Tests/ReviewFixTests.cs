using System.Text;
using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class TranscriptFileTests
{
    static string Asst(string id, int output, string block = "text") =>
        "{\"type\":\"assistant\",\"message\":{\"id\":\"" + id + "\",\"content\":[{\"type\":\"" + block + "\"}],\"usage\":{\"input_tokens\":1,\"output_tokens\":" + output + "}}}";

    static void Append(MemoryStream s, string text) { s.Seek(0, SeekOrigin.End); var b = Encoding.UTF8.GetBytes(text); s.Write(b); }

    [Fact]
    public void Poll_PartialTailLine_IsCountedOnceWhenCompleted()
    {
        var s = new MemoryStream(); var f = new TranscriptFile();
        var line = Asst("a", 10);
        Append(s, line.Substring(0, 20));
        f.Poll(s);
        Assert.Equal(0, f.Usage.Total);
        Append(s, line.Substring(20) + "\n");
        f.Poll(s);
        f.Poll(s);
        Assert.Equal(11, f.Usage.Total);
    }

    [Fact]
    public void Poll_HandlesCrLfAndMultibyteSplit()
    {
        var s = new MemoryStream(); var f = new TranscriptFile();
        var bytes = Encoding.UTF8.GetBytes("{\"type\":\"user\",\"x\":\"şğü\"}\r\n" + Asst("b", 5) + "\r\n");
        int cut = Array.IndexOf(bytes, (byte)0xC5) + 1; // 'ş' ortasından böl
        s.Write(bytes, 0, cut); f.Poll(s);
        s.Write(bytes, cut, bytes.Length - cut); f.Poll(s);
        Assert.Equal(6, f.Usage.Total);
    }

    [Fact]
    public void Poll_TruncatedFile_StartsOver()
    {
        var s = new MemoryStream(); var f = new TranscriptFile();
        Append(s, Asst("a", 10) + "\n" + Asst("b", 10) + "\n");
        f.Poll(s);
        s.SetLength(0);
        Append(s, Asst("c", 3) + "\n");
        f.Poll(s);
        Assert.Equal(4, f.Usage.Total);
    }

    [Fact]
    public void Pending_FollowsLastMeaningfulRecord()
    {
        var acc = new TranscriptAccumulator();
        acc.Add("{\"type\":\"user\",\"message\":{\"content\":\"merhaba\"}}");
        Assert.True(acc.Pending);
        acc.Add(Asst("a", 1, "tool_use"));
        Assert.True(acc.Pending);
        acc.Add("{\"type\":\"summary\"}");
        Assert.True(acc.Pending);
        acc.Add(Asst("b", 1, "text"));
        Assert.False(acc.Pending);
        acc.Add("{\"type\":\"user\",\"message\":{\"content\":[{\"type\":\"text\",\"text\":\"[Request interrupted by user]\"}]}}");
        Assert.False(acc.Pending);
    }

    [Fact]
    public void Fresh_ExcludesCacheReads() => Assert.Equal(1 + 2 + 3, new TokenUsage(1, 2, 3, 1000).Fresh);
}

public class ClaudeSessionKeyTests
{
    [Fact]
    public void SubagentFiles_GroupWithParentSession()
    {
        var main = Path.Combine("p", "proj", "sid.jsonl");
        var sub = Path.Combine("p", "proj", "sid", "subagents", "agent-1.jsonl");
        Assert.Equal(ClaudeSessionKey.For(main), ClaudeSessionKey.For(sub));
        Assert.NotEqual(ClaudeSessionKey.For(main), ClaudeSessionKey.For(Path.Combine("p", "proj", "other.jsonl")));
    }
}

public class MultiSessionTrackerTests
{
    static readonly DateTime T0 = new(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void SumsTokensOfAllRunningSessions()
    {
        var t = new ClaudeActivityTracker();
        var s = t.Update(new[] { new ClaudeSession(T0, false, 100), new ClaudeSession(T0.AddSeconds(-1), false, 50), new ClaudeSession(T0.AddHours(-1), false, 9999) }, T0);
        Assert.Equal(150, s!.Tokens);
        Assert.Equal("Claude çalışıyor (2 oturum)", s.Text);
    }

    [Fact]
    public void PendingToolCall_StaysRunningUpToFiveMinutes()
    {
        var t = new ClaudeActivityTracker();
        t.Update(new[] { new ClaudeSession(T0, true, 10) }, T0);
        Assert.Equal(AiState.Running, t.Update(new[] { new ClaudeSession(T0, true, 10) }, T0.AddMinutes(4.9))!.State);
        Assert.Equal(AiState.Done, t.Update(new[] { new ClaudeSession(T0, true, 10) }, T0.AddMinutes(5))!.State);
    }
}

public class AiSlotsTests
{
    static readonly DateTime T0 = new(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ClaudeDone_DoesNotHideExternalRunning()
    {
        var m = new IslandStateMachine();
        m.SetAi(new AiStatus("Codex", AiState.Running, "", null, T0));
        m.SetAi(new AiStatus("Claude", AiState.Running, "", 5, T0.AddSeconds(1)));
        Assert.Equal("Claude", m.Current(T0.AddSeconds(1)).Ai!.Source);
        m.SetAi(new AiStatus("Claude", AiState.Done, "", 5, T0.AddSeconds(2)));
        Assert.Equal("Codex", m.Current(T0.AddSeconds(3)).Ai!.Source);
    }

    [Fact]
    public void Running_ExpiresAfterTenMinutesWithoutUpdate()
    {
        var m = new IslandStateMachine();
        m.SetAi(new AiStatus("Codex", AiState.Running, "", null, T0));
        Assert.Equal(IslandViewKind.Ai, m.Current(T0.AddMinutes(9.9)).Kind);
        Assert.Equal(IslandViewKind.Idle, m.Current(T0.AddMinutes(10)).Kind);
    }
}
