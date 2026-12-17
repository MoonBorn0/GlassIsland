using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class AiStatusTests
{
    static readonly DateTime Now = new(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void TryParse_ReadsAllFields()
    {
        Assert.True(AiStatus.TryParse("""{"source":"Codex","state":"running","text":"Derleniyor","tokens":1234}""", Now, out var s));
        Assert.Equal(new AiStatus("Codex", AiState.Running, "Derleniyor", 1234, Now), s);
    }

    [Fact]
    public void TryParse_DefaultsSourceAndText()
    {
        Assert.True(AiStatus.TryParse("""{"state":"DONE"}""", Now, out var s));
        Assert.Equal(new AiStatus("Uygulama", AiState.Done, "", null, Now), s);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{bad")]
    [InlineData("[]")]
    [InlineData("""{"source":"x"}""")]
    [InlineData("""{"state":"sleeping"}""")]
    [InlineData("""{"state":5}""")]
    public void TryParse_RejectsInvalid(string json)
    {
        Assert.False(AiStatus.TryParse(json, Now, out var s));
        Assert.Null(s);
    }
}
