using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class AiSessionTests
{
    static readonly DateTime Now = new(2026, 12, 23, 10, 0, 0, DateTimeKind.Utc);
    static AiSession S(string id, AiState state, int minutesAgo = 0, string? message = null) => new("Claude", id, "p", state, Now.AddMinutes(-minutesAgo), message);

    [Fact]
    public void WaitingFirstThenWorkingThenFinished()
    {
        var book = new AiSessionBook();
        book.Update("Claude", [S("bitti", AiState.Done), S("eski", AiState.Running, 2), S("yeni", AiState.Running, 1), S("bekler", AiState.Waiting, 3)], Now);
        book.Update("Codex", [S("c", AiState.Running) with { Source = "Codex" }], Now);
        Assert.Equal(["bekler", "c", "yeni", "eski", "bitti"], book.List().Select(s => s.Id));
    }

    [Fact]
    public void MissingSessionIsFinishedAndForgottenAfterAnHour()
    {
        var book = new AiSessionBook();
        book.Update("Claude", [S("a", AiState.Running), S("b", AiState.Done, message: "tamam")], Now);
        book.Update("Codex", [], Now);
        Assert.Equal(AiState.Running, book.List()[0].State);
        book.Update("Claude", [], Now);
        Assert.All(book.List(), s => Assert.Equal(AiState.Done, s.State));
        Assert.Equal("tamam", book.List()[1].Message);
        book.Update("Claude", [], Now + AiSessionBook.KeepFinished + TimeSpan.FromSeconds(1));
        Assert.Empty(book.List());
    }

    [Fact]
    public void MessageOnlyWhenFinishedAndNotEndless()
    {
        var book = new AiSessionBook();
        book.Update("Claude", [S("a", AiState.Running, message: "yarım"), S("b", AiState.Done, 1, " "), S("c", AiState.Done, 2, new string('x', 30_000))], Now);
        Assert.Equal([null, null, AiSessionBook.MaxMessage + 1], book.List().Select(s => s.Message?.Length));
    }

    [Fact]
    public void ClaudeSessionsUseHooksThenTranscript()
    {
        var hooks = new ClaudeHookTracker();
        var sessions = new Dictionary<string, ClaudeSession>
        {
            ["a"] = new(Now, true, 1, "bir"), ["b"] = new(Now, true, 1, "iki", "kayıt"), ["c"] = new(Now, true, 1, "üç"), ["d"] = new(Now.AddMinutes(-1), false, 1, "dört", "kayıttan"),
        };
        hooks.Apply(new("a", "UserPromptSubmit"), Now, 7);
        hooks.Apply(new("a", "Notification", null, "permission_prompt"), Now);
        hooks.Apply(new("b", "Stop", LastMessage: "kancadan"), Now);
        var list = ClaudeActivityTracker.List(sessions, hooks, Now).ToDictionary(s => s.Id);
        Assert.Equal((AiState.Waiting, true, "bir"), (list["a"].State, list["a"].CanFocus, list["a"].Folder));
        Assert.Equal((AiState.Done, false, "kancadan"), (list["b"].State, list["b"].CanFocus, list["b"].Message));
        Assert.Equal(AiState.Running, list["c"].State);
        Assert.Equal((AiState.Done, "kayıttan"), (list["d"].State, list["d"].Message));
        hooks.Apply(new("b", "UserPromptSubmit"), Now);
        Assert.Null(hooks.MessageOf("b"));
    }

    [Fact]
    public void StopHookCarriesTheLastMessage()
    {
        Assert.True(ClaudeHook.TryParse("""{"session_id":"a","hook_event_name":"Stop","last_assistant_message":"İş bitti."}""", out var hook));
        Assert.Equal("İş bitti.", hook.LastMessage);
    }

    [Fact]
    public void ClaudeTranscriptGivesFolderAndFinalText()
    {
        var t = new TranscriptAccumulator();
        t.Add("""{"type":"user","cwd":"C:\\x\\proje","message":{"content":"yap"}}""");
        t.Add("""{"type":"assistant","cwd":"C:\\x\\proje\\src","message":{"id":"1","stop_reason":"tool_use","content":[{"type":"text","text":"bakıyorum"}]}}""");
        Assert.Null(t.LastMessage);
        t.Add("""{"type":"assistant","message":{"id":"2","stop_reason":"end_turn","content":[{"type":"text","text":"Bitti."}]}}""");
        Assert.Equal(("proje", "Bitti."), (t.Folder, t.LastMessage));
        t.Add("""{"type":"user","message":{"content":"devam"}}""");
        Assert.Null(t.LastMessage);
    }

    [Fact]
    public void InterruptIsSeenUntilTheNextPrompt()
    {
        var t = new TranscriptAccumulator();
        t.Add("""{"type":"user","message":{"content":[{"type":"tool_result","content":"red"}]}}""");
        Assert.False(t.Interrupted);
        t.Add("""{"type":"user","message":{"content":[{"type":"text","text":"[Request interrupted by user for tool use]"}]}}""");
        Assert.True(t.Interrupted);
        t.Add("""{"type":"user","message":{"content":"devam"}}""");
        Assert.False(t.Interrupted);
    }

    [Fact]
    public void CodexTranscriptGivesFolderAndLastMessage()
    {
        var t = new CodexTranscript();
        t.Add("""{"timestamp":"2026-12-23T09:50:00Z","type":"session_meta","payload":{"cwd":"C:\\x\\proje"}}""");
        Assert.Null(t.ReadSession("a", Now, Now));
        t.Add("""{"timestamp":"2026-12-23T09:59:30Z","type":"event_msg","payload":{"type":"task_started"}}""");
        Assert.Equal(AiState.Running, t.ReadSession("a", Now, Now)!.State);
        Assert.Equal(AiState.Done, t.ReadSession("a", Now, Now.AddMinutes(5))!.State);
        t.Add("""{"timestamp":"2026-12-23T10:00:00Z","type":"event_msg","payload":{"type":"task_complete","last_agent_message":"Tamam."}}""");
        var expectedProgress = new AiProgress(Array.Empty<AiStep>(), AiActivity.None, new(2026, 12, 23, 9, 59, 30, DateTimeKind.Utc));
        Assert.Equal(new AiSession("Codex", "a", "proje", AiState.Done, Now, "Tamam.", Progress: expectedProgress), t.ReadSession("a", Now, Now));
    }

    [Fact]
    public void OldHooksAreOfferedAnUpdate()
    {
        var full = ClaudeHookInstaller.Install(null, "k");
        Assert.False(ClaudeHookInstaller.NeedsUpdate(null, "k"));
        Assert.False(ClaudeHookInstaller.NeedsUpdate("""{"hooks":{"Stop":[{"hooks":[{"type":"command","command":"mine"}]}]}}""", "k"));
        Assert.False(ClaudeHookInstaller.NeedsUpdate(full, "k"));
        Assert.True(ClaudeHookInstaller.NeedsUpdate(full, "yeni"));
        var old = System.Text.Json.Nodes.JsonNode.Parse(full)!;
        old["hooks"]!.AsObject().Remove("PermissionRequest");
        Assert.True(ClaudeHookInstaller.NeedsUpdate(old.ToJsonString(), "k"));
    }
}
