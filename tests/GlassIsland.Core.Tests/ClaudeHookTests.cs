using GlassIsland.Core;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GlassIsland.Core.Tests;

public class ClaudeHookTests
{
    static readonly DateTime Now = new(2026, 12, 17, 10, 0, 0, DateTimeKind.Utc);
    static ClaudeHook Permission(string id) => new(id, "Notification", "log", "permission_prompt");

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"session_id":1,"hook_event_name":"Stop"}""")]
    public void BadBodyIsRejected(string body) => Assert.False(ClaudeHook.TryParse(body, out _));

    [Fact]
    public void OnlyPermissionRequestsStartWaiting()
    {
        var tracker = new ClaudeHookTracker();
        Assert.True(ClaudeHook.TryParse("""
            {"session_id":"a","transcript_path":"log","cwd":"p","hook_event_name":"Notification","message":"PERMISSION needed"}
            """, out var hook));
        tracker.Apply(hook!, Now);
        tracker.Apply(Permission("b"), Now);
        tracker.Apply(new("c", "Notification", null, "idle_prompt", "permission"), Now);
        tracker.Apply(new("d", "Notification", null, "other", "permission"), Now);
        tracker.Apply(new("a", "Notification", null, "idle_prompt"), Now);
        Assert.Equal(new[] { "a", "b" }, tracker.Waiting);
    }

    [Theory]
    [InlineData("PreToolUse")]
    [InlineData("PostToolUse")]
    [InlineData("UserPromptSubmit")]
    [InlineData("Stop")]
    [InlineData("SubagentStop")]
    [InlineData("SessionEnd")]
    public void ClearsOnlyItsSession(string name)
    {
        var tracker = new ClaudeHookTracker();
        tracker.Apply(Permission("a"), Now);
        tracker.Apply(Permission("b"), Now);
        tracker.Apply(new("a", name), Now);
        Assert.Equal("b", Assert.Single(tracker.Waiting));
        Assert.Equal(name == "Stop", tracker.IsStopped("a"));
    }

    [Fact]
    public void TranscriptGracePeriodAndTimeout()
    {
        var tracker = new ClaudeHookTracker();
        tracker.Apply(Permission("a"), Now);
        tracker.Apply(Permission("b"), Now);
        tracker.Refresh(Now.AddSeconds(10), (id, path) => id == "a" && path == "log" ? Now.AddSeconds(3.1) : Now.AddSeconds(3));
        Assert.Equal("b", Assert.Single(tracker.Waiting));
        tracker.Refresh(Now + IslandStateMachine.AiRunningTimeout, (_, _) => null);
        Assert.Empty(tracker.Waiting);
    }

    [Fact]
    public void WaitingWinsAndStopDoesNotReviveFromRecentFile()
    {
        var tracker = new ClaudeHookTracker();
        var activity = new ClaudeActivityTracker();
        var sessions = new Dictionary<string, ClaudeSession> { ["a"] = new(Now, true, 50), ["b"] = new(Now, false, 10) };
        tracker.Apply(new("a", "UserPromptSubmit"), Now, 1);
        tracker.Apply(new("b", "UserPromptSubmit"), Now, 2);
        tracker.Apply(Permission("a"), Now);
        Assert.Equal(1, tracker.FocusWindow);
        tracker.Apply(Permission("b"), Now);
        Assert.Equal(new AiStatus("Claude", AiState.Waiting, "Claude onay bekliyor (2 oturum)", 60, Now),
            activity.Update(sessions, tracker, Now));
        tracker.Apply(new("a", "Stop"), Now);
        Assert.Equal(AiState.Waiting, activity.Update(sessions, tracker, Now, true)!.State);
        tracker.Apply(new("b", "Stop"), Now);
        Assert.Equal(2, tracker.FocusWindow);
        Assert.Equal(AiState.Done, activity.Update(sessions, tracker, Now, true)!.State);
        Assert.Null(activity.Update(sessions, tracker, Now.AddSeconds(2)));
        tracker.Apply(new("a", "UserPromptSubmit"), Now.AddSeconds(3), 3);
        Assert.Equal(50, activity.Update(sessions, tracker, Now.AddSeconds(3))!.Tokens);
    }
}

public class ClaudeHookInstallerTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void EmptySettingsRoundTrip(string? input)
    {
        var result = ClaudeHookInstaller.Install(input, "k");
        Assert.True(ClaudeHookInstaller.IsInstalled(result, "k"));
        Assert.Equal(8, JsonNode.Parse(result)!["hooks"]!.AsObject().Count);
        Assert.Equal(result, ClaudeHookInstaller.Install(result, "k"));
        Assert.Equal("{}", ClaudeHookInstaller.Uninstall(result));
    }

    [Fact]
    public void ExistingOrderAndCommandsSurvive()
    {
        const string input = """
            {"model":"abc","hooks":{"Other":[],"Stop":[{"matcher":"x","hooks":[{"type":"command","command":"echo hi"}]}]},"env":{"Z":"z","A":"a"}}
            """;
        var result = ClaudeHookInstaller.Install(input, "k");
        var stop = JsonNode.Parse(result)!["hooks"]!["Stop"]!;
        Assert.Equal("echo hi", stop[0]!["hooks"]![0]!["command"]!.GetValue<string>());
        Assert.Equal(3, stop[1]!["hooks"]![0]!["timeout"]!.GetValue<int>());
        Assert.Equal(result, ClaudeHookInstaller.Install(result, "k"));
        Assert.Equal(input, JsonNode.Parse(ClaudeHookInstaller.Uninstall(result))!.ToJsonString());
    }

    [Fact]
    public void SharedGroupRetainsOtherCommands()
    {
        var settings = JsonNode.Parse(ClaudeHookInstaller.Install(null, "k"))!;
        settings["hooks"]!["Stop"]![0]!["hooks"]!.AsArray().Add(new JsonObject { ["command"] = "echo hello" });
        var result = ClaudeHookInstaller.Uninstall(settings.ToJsonString());
        Assert.Contains("echo hello", result);
        Assert.DoesNotContain("claude-hook", result);
    }

    [Theory]
    [InlineData("{bad")]
    [InlineData("[]")]
    [InlineData("null")]
    public void InvalidSettingsFail(string input)
    {
        Assert.ThrowsAny<JsonException>(() => ClaudeHookInstaller.Install(input, "k"));
        Assert.ThrowsAny<JsonException>(() => ClaudeHookInstaller.Uninstall(input));
    }

    [Fact]
    public void PermissionHookIsHttpAndFollowsTheKey()
    {
        var first = ClaudeHookInstaller.Install(null, "one");
        var hook = JsonNode.Parse(first)!["hooks"]!["PermissionRequest"]![0]!["hooks"]![0]!;
        Assert.Equal("http", hook["type"]!.GetValue<string>());
        Assert.Equal("one", hook["headers"]![ClaudeHookInstaller.KeyHeader]!.GetValue<string>());
        Assert.True(hook["timeout"]!.GetValue<int>() > PermissionQueue.AnswerWindow.TotalSeconds);
        Assert.False(ClaudeHookInstaller.IsInstalled(first, "two"));
        var second = ClaudeHookInstaller.Install(first, "two");
        Assert.True(ClaudeHookInstaller.IsInstalled(second, "two"));
        Assert.DoesNotContain("\"one\"", second);
        Assert.Single(JsonNode.Parse(second)!["hooks"]!["PermissionRequest"]!.AsArray());
    }

    [Fact]
    public void ForeignPermissionHooksSurviveForBothTools()
    {
        const string foreign = """{"hooks":{"PermissionRequest":[{"matcher":"Bash","hooks":[{"type":"command","command":"mine"}]}]}}""";
        Assert.Equal(foreign, JsonNode.Parse(ClaudeHookInstaller.Uninstall(ClaudeHookInstaller.Install(foreign, "k")))!["hooks"] is { } h
            ? new JsonObject { ["hooks"] = h.DeepClone() }.ToJsonString() : "");
        var codex = ClaudeHookInstaller.InstallCodex(foreign, "k");
        Assert.True(ClaudeHookInstaller.IsCodexInstalled(codex, "k"));
        Assert.False(ClaudeHookInstaller.IsCodexInstalled(codex, "other"));
        Assert.Equal(codex, ClaudeHookInstaller.InstallCodex(codex, "k"));
        Assert.Equal(foreign, JsonNode.Parse(ClaudeHookInstaller.UninstallCodex(codex))!.ToJsonString());
        Assert.Equal("{}", ClaudeHookInstaller.UninstallCodex(ClaudeHookInstaller.InstallCodex(null, "k")));
    }
}
