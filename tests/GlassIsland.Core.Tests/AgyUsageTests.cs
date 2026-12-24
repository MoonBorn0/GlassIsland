using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class AgyUsageTests
{
    static readonly DateTime Now = new(2026, 12, 17, 23, 0, 0, DateTimeKind.Utc);

    const string Json = """
    {"status":"SUCCESS","command":{"name":"usage","data":{"groups":[
      {"name":"Gemini Models","buckets":[
        {"id":"gemini-weekly","window":"weekly","remaining_fraction":0.6193641424179077,"reset_time":"2026-12-21T12:36:26Z"},
        {"id":"gemini-5h","window":"5h","remaining_fraction":0.6431103348731995,"reset_time":"2026-12-18T01:07:54Z"}]},
      {"name":"Claude and GPT models","buckets":[{"id":"3p-weekly","remaining_fraction":1},{"id":"3p-5h","remaining_fraction":1}]}]}}}
    """;

    [Fact]
    public void Parse_GeminiBuckets()
    {
        var l = AgyUsage.Parse(Json, Now)!;
        Assert.Equal("Gemini", l.Source);
        Assert.Equal(35.7, l.FiveHour!.UsedPercent, 1);
        Assert.Equal(64.3, l.FiveHour.RemainingPercent, 1);
        Assert.Equal(new DateTime(2026, 12, 18, 1, 7, 54, DateTimeKind.Utc), l.FiveHour.ResetsAtUtc);
        Assert.Equal(38.1, l.Week!.UsedPercent, 1);
    }

    [Fact]
    public void Parse_UnusedWindow_NoResetTime_StaysLive()
    {
        var json = Json.Replace("\"remaining_fraction\":0.6431103348731995,\"reset_time\":\"2026-12-18T01:07:54Z\"", "\"remaining_fraction\":1");
        var l = AgyUsage.Parse(json, Now)!;
        Assert.Equal(0, l.FiveHour!.UsedPercent);
        Assert.Equal(Now.AddHours(5), l.FiveHour.ResetsAtUtc);
    }

    [Theory]
    [InlineData("{\"status\":\"ERROR\"}")]
    [InlineData("nope")]
    public void Parse_Nothing(string json) => Assert.Null(AgyUsage.Parse(json, Now));

    [Fact]
    public void ShouldRead_NeverRead() =>
        Assert.True(AgyUsage.ShouldRead(null, null, Now));

    [Fact]
    public void ShouldRead_UsedAfterRead() =>
        Assert.True(AgyUsage.ShouldRead(Now.AddMinutes(-5), Now.AddMinutes(-1), Now));

    [Fact]
    public void ShouldRead_NotUsedBeforeHour_False() =>
        Assert.False(AgyUsage.ShouldRead(Now.AddMinutes(-59), null, Now));

    [Fact]
    public void ShouldRead_AfterOneHour_True() =>
        Assert.True(AgyUsage.ShouldRead(Now.AddHours(-1), null, Now));

    [Fact]
    public void ShouldRead_UsedBeforeRead_False() =>
        Assert.False(AgyUsage.ShouldRead(Now.AddMinutes(-5), Now.AddMinutes(-10), Now));
}
