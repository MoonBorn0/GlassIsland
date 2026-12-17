using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class CliTranscriptTests
{
    static readonly DateTime Now = DateTime.UtcNow;

    [Fact]
    public void CodexUsesLastCumulativeCountAndExpiresAfterSilence()
    {
        var log = new CodexTranscript();
        log.Add("""{"type":"event_msg","payload":{"type":"task_started"}}""");
        log.Add("""{"type":"event_msg","payload":{"type":"token_count","info":{"total_token_usage":{"input_tokens":5}}}}""");
        log.Add("""{"type":"event_msg","payload":{"type":"token_count","info":{"total_token_usage":{"input_tokens":44776,"cached_input_tokens":6016,"output_tokens":209}}}}""");
        log.Add("""{"type":"event_msg","payload":{"type":"token_count","info":null}}""");
        log.Add("""{"type":"response_item","payload":{"type":"task_complete"}}""");
        log.Add("{");
        Assert.Equal(new AiStatus("Codex", AiState.Running, "Codex çalışıyor", 38969, Now), log.ReadStatus(Now, Now));
        Assert.Null(log.ReadStatus(Now, Now.AddSeconds(121)));
    }

    [Theory]
    [InlineData("", AiState.Done, "Codex bitti")]
    [InlineData(""","error":null""", AiState.Done, "Codex bitti")]
    [InlineData(""","error":{"message":"limit"}""", AiState.Error, "Codex: hata")]
    public void CodexCompletionAppearsOnce(string error, AiState state, string text)
    {
        var log = new CodexTranscript();
        log.Add($$$"""{"type":"event_msg","payload":{"type":"task_complete"{{{error}}}}}""");
        Assert.Equal(new AiStatus("Codex", state, text, 0, Now), log.ReadStatus(Now, Now));
        Assert.Null(log.ReadStatus(Now, Now.AddSeconds(2)));
    }

    [Fact]
    public void GeminiCountsOnlyPlannerAndExcludesCache()
    {
        var log = new GeminiTranscript();
        log.Add("""{"type":"USER_INPUT","input_tokens":50}""");
        log.Add("""{"type":"PLANNER_RESPONSE","input_tokens":2732,"cache_read_tokens":78202,"output_tokens":774}""");
        log.Add("""{"type":"PLANNER_RESPONSE","input_tokens":1,"output_tokens":2}""");
        Assert.Equal(3509, log.Tokens);
        Assert.Equal(3509, log.ReadStatus(Now, Now.AddSeconds(19))!.Tokens);
        Assert.Null(log.ReadStatus(Now, Now.AddSeconds(20)));
    }

    [Fact]
    public void CodexUsesLastLineTimeAndDoesNotReplayOldFinishes()
    {
        var log = new CodexTranscript();
        log.Add("""{"timestamp":"2026-12-16T22:14:34Z","type":"event_msg","payload":{"type":"task_started"}}""");
        var now = new DateTime(2026, 12, 16, 22, 18, 0, DateTimeKind.Utc);
        Assert.Null(log.ReadStatus(now, now));
        log.Add("""{"timestamp":"2026-12-16T22:17:59Z","type":"response_item"}""");
        Assert.Equal(AiState.Running, log.ReadStatus(now, now)!.State);
        log.Add("""{"timestamp":"2026-12-16T22:18:00Z","type":"event_msg","payload":{"type":"task_complete"}}""");
        Assert.Null(log.ReadStatus(now.AddMinutes(1), now.AddMinutes(1)));
    }

    [Fact]
    public void ConcurrentSessionsSumAndFinishOnce()
    {
        var tracker = new CliActivityTracker("Gemini");
        var session = new AiStatus("Gemini", AiState.Running, "Gemini çalışıyor", 500, Now);
        Assert.Equal(session with { Text = "Gemini çalışıyor (2 oturum)", Tokens = 1000 },
            tracker.Update([session, session], Now));
        Assert.Equal("Gemini bitti", tracker.Update([], Now.AddSeconds(20))!.Text);
        Assert.Null(tracker.Update([], Now.AddSeconds(22)));
    }
}
