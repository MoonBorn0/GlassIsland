using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class ClaudeTranscriptTests
{
    static string Assistant(string id, int input, int output, int cacheCreate = 0, int cacheRead = 0) =>
        "{\"type\":\"assistant\",\"message\":{\"id\":\"" + id + "\",\"usage\":{\"input_tokens\":" + input + ",\"output_tokens\":" + output + ",\"cache_creation_input_tokens\":" + cacheCreate + ",\"cache_read_input_tokens\":" + cacheRead + "}}}";

    [Fact]
    public void SumUsage_AddsAssistantUsage()
    {
        var u = ClaudeTranscript.SumUsage(new[] { Assistant("a", 10, 20, 3, 100), Assistant("b", 5, 7, 0, 50) });
        Assert.Equal(new TokenUsage(15, 27, 3, 150), u);
        Assert.Equal(195, u.Total);
    }

    [Fact]
    public void SumUsage_DedupesByMessageId()
    {
        var line = Assistant("same", 10, 20);
        var u = ClaudeTranscript.SumUsage(new[] { line, line, line });
        Assert.Equal(30, u.Total);
    }

    [Fact]
    public void SumUsage_SkipsMalformedAndNonAssistant()
    {
        var lines = new[]
        {
            "{bad", "", """{"type":"user","message":{"usage":{"input_tokens":999}}}""",
            """{"type":"assistant","message":{"id":"x"}}""", Assistant("ok", 1, 2),
            """{"type":"assistant","message":{"id":"y","usage":{"output_tokens":4}}}""",
        };
        Assert.Equal(new TokenUsage(1, 6, 0, 0), ClaudeTranscript.SumUsage(lines));
    }
}
