using System.Text.Json;
using System.Text.Json.Nodes;
using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class UserQuestionTests
{
    static readonly DateTime Now = new(2026, 12, 23, 10, 0, 0, DateTimeKind.Utc), Later = Now + PermissionQueue.ClickGuard;
    const string Two = """
        {"questions":[
          {"question":"Renk?","header":"Renk","multiSelect":false,"options":[{"label":"Kırmızı","description":"Sıcak"},{"label":"Mavi","description":"Soğuk","preview":"[##]"}]},
          {"question":"Meyve?","header":"Meyve","multiSelect":true,"options":[{"label":"Elma","description":""},{"label":"Armut, olgun","description":"x"},{"label":"İncir","description":"y"}]}],
         "metadata":{"source":"z"}}
        """;

    static string Body(string input) =>
        $$"""{"session_id":"s","hook_event_name":"PermissionRequest","tool_name":"AskUserQuestion","cwd":"C:\\a\\proje","tool_input":{{input}}}""";

    static PermissionTicket Shown(PermissionQueue queue)
    {
        Assert.True(PermissionRequest.TryParse("Claude", Body(Two), out var request));
        var ticket = queue.Add(request, Now);
        queue.MarkShown(ticket, Now);
        return ticket;
    }

    [Fact]
    public void ReadsEveryQuestionAndOption()
    {
        var questions = Shown(new()).Request.Questions!;
        Assert.Equal(2, questions.Count);
        Assert.Equal(("Renk", "Renk?", false), (questions[0].Header, questions[0].Text, questions[0].MultiSelect));
        Assert.Equal(new QuestionOption("Mavi", "Soğuk\n[##]"), questions[0].Options[1]);
        Assert.True(questions[1].MultiSelect);
        Assert.Equal(["Elma", "Armut, olgun", "İncir"], questions[1].Options.Select(o => o.Label));
    }

    [Theory]
    [InlineData("""{"questions":[]}""")]
    [InlineData("""{"questions":"x"}""")]
    [InlineData("""{"questions":[{"question":"a","options":[]}]}""")]
    [InlineData("""{"questions":[{"question":"a","options":[{"description":"adsız"}]}]}""")]
    [InlineData("""{"questions":[{"question":"a","options":[{"label":"x"},{"label":"x"}]}]}""")]
    [InlineData("""{"questions":[{"question":"a","options":[{"label":"x"}]},{"question":"a","options":[{"label":"y"}]}]}""")]
    public void UnclearQuestionsStayInTheTerminal(string input) =>
        Assert.False(PermissionRequest.TryParse("Claude", Body(input), out _));

    [Fact]
    public void OnlyClaudeQuestionsAndNotTooLong()
    {
        Assert.False(PermissionRequest.TryParse("Codex", Body(Two), out _));
        Assert.False(PermissionRequest.TryParse("Claude", Body(Two.Replace("Sıcak", new string('x', PermissionRequest.MaxText))), out _));
    }

    [Fact]
    public void AnswersGoBackWithTheOriginalInput()
    {
        var queue = new PermissionQueue();
        var ticket = Shown(queue);
        Assert.True(queue.Answer(ticket, [[1], [2, 1]], Later));
        Assert.Equal(PermissionAnswer.Allow, ticket.Answered.Result);
        var output = JsonNode.Parse(PermissionRequest.Reply(ticket, PermissionAnswer.Allow))!["hookSpecificOutput"]!;
        Assert.Equal("PermissionRequest", output["hookEventName"]!.GetValue<string>());
        Assert.Equal("allow", output["decision"]!["behavior"]!.GetValue<string>());
        var input = output["decision"]!["updatedInput"]!;
        Assert.Equal("Mavi", input["answers"]!["Renk?"]!.GetValue<string>());
        Assert.Equal("\"Armut, olgun\", İncir", input["answers"]!["Meyve?"]!.GetValue<string>());
        input.AsObject().Remove("answers");
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(Two), input));
    }

    public static TheoryData<int[][]> Incomplete => new() { new int[][] { [0] }, new int[][] { [], [0] }, new int[][] { [0], [] }, new int[][] { [0, 1], [0] }, new int[][] { [2], [0] }, new int[][] { [-1], [0] } };

    [Theory, MemberData(nameof(Incomplete))]
    public void IncompleteAnswersAreNotSent(int[][] choices)
    {
        var queue = new PermissionQueue();
        var ticket = Shown(queue);
        Assert.False(queue.Answer(ticket, choices, Later));
        Assert.False(ticket.Answered.IsCompleted);
    }

    [Fact]
    public void QuestionIsNeverAnsweredByAPlainAllowOrAnEarlyClick()
    {
        var queue = new PermissionQueue();
        var ticket = Shown(queue);
        Assert.False(queue.Answer(ticket, PermissionAnswer.Allow, Later));
        Assert.False(queue.Answer(ticket, [[0], [0]], Later.AddMilliseconds(-1)));
        Assert.Equal("", PermissionRequest.Reply(ticket, PermissionAnswer.Allow));
        queue.Dismiss(ticket);
        Assert.Equal("", PermissionRequest.Reply(ticket, ticket.Answered.Result));
    }

    [Fact]
    public void AnsweringInTheTerminalClosesTheCard()
    {
        var queue = new PermissionQueue();
        var ticket = Shown(queue);
        queue.Observe(new("s", "PostToolUse", Tool: "Bash", Input: "{}"));
        Assert.False(ticket.Answered.IsCompleted);
        queue.Observe(new("s", "PostToolUse", Tool: "AskUserQuestion", Input: """{"questions":[],"answers":{}}"""));
        Assert.Equal(PermissionAnswer.None, ticket.Answered.Result);
    }

    [Fact]
    public void QuestionCardIsTaller()
    {
        var machine = new IslandStateMachine();
        Shown(machine.Permissions);
        Assert.Equal((IslandLayout.PanelWidth, IslandLayout.QuestionHeight), IslandLayout.SizeFor(machine.Current(Now), false, false));
    }
}
