using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class ClaudeUsageApiTests
{
    static readonly DateTime Now = new(2026, 12, 18, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Parse_RealShape()
    {
        const string json = """
        {"five_hour":{"utilization":61.0,"utilization_precise":60.6,"resets_at":"2026-12-18T00:50:00+00:00"},
         "seven_day":{"utilization":78.0,"resets_at":"2026-12-20T05:00:00+00:00"},"seven_day_opus":null,"extra_usage":{"is_enabled":false}}
        """;
        var l = ClaudeUsageApi.Parse(json, Now)!;
        Assert.Equal("Claude", l.Source);
        Assert.Equal(60.6, l.FiveHour!.UsedPercent);
        Assert.Equal(new DateTime(2026, 12, 18, 0, 50, 0, DateTimeKind.Utc), l.FiveHour.ResetsAtUtc);
        Assert.Equal(78, l.Week!.UsedPercent);
        Assert.Equal(DateTimeKind.Utc, l.Week.ResetsAtUtc.Kind);
    }

    [Theory]
    [InlineData("""{"five_hour":null,"seven_day":null}""")]
    [InlineData("""{"error":"unauthorized"}""")]
    [InlineData("not json")]
    public void Parse_Nothing(string json) => Assert.Null(ClaudeUsageApi.Parse(json, Now));

    [Fact]
    public void Token_ValidAndExpired()
    {
        long Ms(DateTime t) => new DateTimeOffset(t).ToUnixTimeMilliseconds();
        string Cred(DateTime exp) => "{\"claudeAiOauth\":{\"accessToken\":\"abc\",\"expiresAt\":" + Ms(exp) + "}}";
        Assert.Equal("abc", ClaudeUsageApi.ReadAccessToken(Cred(Now.AddHours(1)), Now));
        Assert.Null(ClaudeUsageApi.ReadAccessToken(Cred(Now.AddSeconds(30)), Now));
        Assert.Null(ClaudeUsageApi.ReadAccessToken("{}", Now));
    }

    [Fact]
    public void Renewal_OnlyWhenExpiredAndRenewable()
    {
        long Ms(DateTime t) => new DateTimeOffset(t).ToUnixTimeMilliseconds();
        string Cred(DateTime exp, string refresh) =>
            "{\"claudeAiOauth\":{\"accessToken\":\"abc\"," + refresh + "\"expiresAt\":" + Ms(exp) + "}}";
        const string refresh = "\"refreshToken\":\"r\",";
        Assert.True(ClaudeUsageApi.NeedsRenewal(Cred(Now.AddHours(-10), refresh), Now));
        Assert.False(ClaudeUsageApi.NeedsRenewal(Cred(Now.AddHours(1), refresh), Now));
        Assert.False(ClaudeUsageApi.NeedsRenewal(Cred(Now.AddHours(-10), ""), Now));
        Assert.False(ClaudeUsageApi.NeedsRenewal("{}", Now));
        Assert.False(ClaudeUsageApi.NeedsRenewal("not json", Now));
    }

    [Theory]
    [InlineData(950, "950")]
    [InlineData(8_240, "8.2K")]
    [InlineData(61_300, "61K")]
    [InlineData(818_040, "818K")]
    [InlineData(999_600, "1M")]
    [InlineData(1_240_000, "1.2M")]
    [InlineData(13_977_621, "14M")]
    public void Compact(long t, string s) => Assert.Equal(s, TokenFormatter.Compact(t));
}
