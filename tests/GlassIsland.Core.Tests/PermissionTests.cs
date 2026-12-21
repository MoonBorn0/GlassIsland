using System.Text.Json;
using System.Text.Json.Nodes;
using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class PermissionRequestTests
{
    static string Body(string tool, string input) =>
        $$"""{"session_id":"s","hook_event_name":"PermissionRequest","tool_name":"{{tool}}","cwd":"C:\\Users\\a\\proje","tool_input":{{input}}}""";

    static PermissionRequest Parse(string tool, string input)
    {
        Assert.True(PermissionRequest.TryParse("Claude", Body(tool, input), out var request));
        return request;
    }

    [Fact]
    public void ShowsTheWholeCommandWithoutTheModelsDescription()
    {
        var request = Parse("Bash", """{"command":"git push\n  --force","description":"Durumu göster","timeout":5}""");
        Assert.Equal("git push\n  --force", request.Text);
        Assert.Equal("proje", request.Folder);
        Assert.Null(request.AgentId);
    }

    [Fact]
    public void ShowsFieldsThatChangeWhatRuns() =>
        Assert.Equal("ls\ndangerouslyDisableSandbox: true", Parse("Bash", """{"command":"ls","dangerouslyDisableSandbox":true}""").Text);

    [Fact]
    public void OtherToolsShowEveryField() =>
        Assert.Equal("file_path: a.txt\nnew_string:\nx\ny", Parse("Edit", """{"file_path":"a.txt","new_string":"x\ny"}""").Text);

    [Fact]
    public void HiddenCharactersAreMadeVisible() =>
        Assert.Equal("a\\u202Eb\\u001Bc\\u000Dd", Parse("Bash", """{"command":"a\u202eb\u001bc\rd"}""").Text);

    [Theory]
    [InlineData("AskUserQuestion", """{"questions":[]}""")]
    [InlineData("ExitPlanMode", """{"plan":"x"}""")]
    [InlineData("Bash", "{}")]
    [InlineData("Bash", "null")]
    public void LeavesTheseToTheTerminal(string tool, string input) =>
        Assert.False(PermissionRequest.TryParse("Claude", Body(tool, input), out _));

    [Fact]
    public void LeavesUnreadableRequestsToTheTerminal()
    {
        var input = JsonSerializer.Serialize(new { command = new string('x', PermissionRequest.MaxText + 1) });
        Assert.False(PermissionRequest.TryParse("Claude", Body("Bash", input), out _));
        Assert.False(PermissionRequest.TryParse("Claude", "{", out _));
        Assert.False(PermissionRequest.TryParse("Claude", """{"session_id":"s","hook_event_name":"Stop"}""", out _));
    }

    [Fact]
    public void Replies()
    {
        static string? Behavior(PermissionAnswer a) =>
            JsonNode.Parse(PermissionRequest.Reply(a))!["hookSpecificOutput"]!["decision"]!["behavior"]!.GetValue<string>();
        Assert.Equal("allow", Behavior(PermissionAnswer.Allow));
        Assert.Equal("deny", Behavior(PermissionAnswer.Deny));
        Assert.Equal("", PermissionRequest.Reply(PermissionAnswer.None));
    }
}

public class PermissionQueueTests
{
    static readonly DateTime Now = new(2026, 12, 22, 10, 0, 0, DateTimeKind.Utc);
    static readonly DateTime Later = Now + PermissionQueue.ClickGuard;

    static PermissionRequest Request(string session = "s", string? agent = null, string input = "{}", string source = "Claude") =>
        new(source, session, agent, "Bash", "ls", null, "log", input);

    static void AssertDismissed(PermissionTicket ticket)
    {
        Assert.True(ticket.Answered.IsCompleted);
        Assert.Equal(PermissionAnswer.None, ticket.Answered.Result);
    }

    [Fact]
    public void ClicksCountOnlyAfterTheCardHasBeenVisible()
    {
        var queue = new PermissionQueue();
        var ticket = queue.Add(Request(), Now);
        Assert.False(queue.Answer(ticket, PermissionAnswer.Allow, Later)); // ekranda hiç görünmedi
        queue.MarkShown(ticket, Now);
        Assert.False(queue.Answer(ticket, PermissionAnswer.Allow, Later.AddMilliseconds(-1)));
        queue.MarkShown(ticket, Later); // her yenilemede çağrılır; süreyi baştan başlatmaz
        Assert.True(queue.Answer(ticket, PermissionAnswer.Allow, Later));
        Assert.Equal(PermissionAnswer.Allow, ticket.Answered.Result);
        Assert.False(queue.Answer(ticket, PermissionAnswer.Deny, Later));
    }

    [Fact]
    public void DoubleClickDoesNotAnswerTheNextRequest()
    {
        var queue = new PermissionQueue();
        var first = queue.Add(Request(), Now);
        var second = queue.Add(Request(), Now);
        queue.MarkShown(first, Now);
        Assert.True(queue.Answer(first, PermissionAnswer.Allow, Later));
        Assert.Same(second, queue.Current);
        queue.MarkShown(second, Later);
        Assert.False(queue.Answer(second, PermissionAnswer.Allow, Later.AddMilliseconds(200)));
        Assert.False(second.Answered.IsCompleted);
    }

    [Fact]
    public void FinishedToolClosesOnlyItsOwnRequest()
    {
        var queue = new PermissionQueue();
        var a = queue.Add(Request(input: "1"), Now);
        var b = queue.Add(Request(input: "2"), Now);
        queue.Observe(new("s", "PreToolUse", Tool: "Bash", Input: "2"));
        queue.Observe(new("other", "PostToolUse", Tool: "Bash", Input: "1"));
        Assert.Equal(2, queue.Count);
        queue.Observe(new("s", "PostToolUse", Tool: "Bash", Input: "1"));
        AssertDismissed(a);
        Assert.False(b.Answered.IsCompleted);
    }

    [Fact]
    public void MainAgentStoppingKeepsBackgroundAgentsRequest()
    {
        var queue = new PermissionQueue();
        var main = queue.Add(Request(), Now);
        var agent = queue.Add(Request(agent: "x"), Now);
        var codex = queue.Add(Request(source: "Codex"), Now);
        queue.Observe(new("s", "Stop"));
        AssertDismissed(main);
        Assert.False(agent.Answered.IsCompleted);
        queue.Observe(new("s", "SessionEnd"));
        AssertDismissed(agent);
        Assert.False(codex.Answered.IsCompleted);
    }

    [Fact]
    public void AnswerInTerminalIsNoticedFromTheTranscript()
    {
        var queue = new PermissionQueue();
        var main = queue.Add(Request(), Now);
        var agent = queue.Add(Request(agent: "x"), Now);
        queue.Refresh((_, _) => Now.AddSeconds(3));
        queue.Refresh((_, _) => null);
        Assert.False(main.Answered.IsCompleted);
        queue.Refresh((_, _) => Now.AddSeconds(3.1));
        AssertDismissed(main);
        Assert.False(agent.Answered.IsCompleted);
    }

    [Fact]
    public void CardComesBeforeEverythingAndStaysOpenUnderTheMouse()
    {
        var machine = new IslandStateMachine();
        machine.ShowLevel(LevelKind.Volume, 0.5, Now);
        var ticket = machine.Permissions.Add(Request(), Now);
        var view = machine.Current(Now);
        Assert.Equal(IslandViewKind.Permission, view.Kind);
        Assert.Same(ticket, view.Permission);
        Assert.False(view.Tucked);
        Assert.False(IslandLayout.IsPanelOpen(view.Kind, hovered: true));
        Assert.Equal((IslandLayout.PanelWidth, IslandLayout.PanelHeight), IslandLayout.SizeFor(view, false, fullscreen: true));
        machine.Permissions.Dismiss(ticket);
        Assert.Equal(IslandViewKind.Level, machine.Current(Now).Kind);
    }

    [Fact]
    public void AnsweringClearsTheWaitingState()
    {
        var hooks = new ClaudeHookTracker();
        hooks.Apply(new("s", "Notification", null, "permission_prompt"), Now);
        hooks.Answered("s");
        Assert.Empty(hooks.Waiting);
    }
}
