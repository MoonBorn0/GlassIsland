using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public sealed class OdaLinkTests
{
    static readonly Uri Site = OdaLink.Site;

    [Theory]
    [InlineData("https://oda.sengineer.workers.dev", true)]
    [InlineData("https://ODA.SENGINEER.WORKERS.DEV/room?id=2", true)]
    [InlineData("http://oda.sengineer.workers.dev", false)]
    [InlineData("https://oda.sengineer.workers.dev:444", false)]
    [InlineData("https://oda.sengineer.workers.dev.evil.com", false)]
    [InlineData("https://oda.sengineer.workers.dev@evil.com", false)]
    [InlineData("https://evil.com@oda.sengineer.workers.dev", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void SameOriginChecksSchemeHostPortAndUserInfo(string? url, bool expected) =>
        Assert.Equal(expected, OdaLink.SameOrigin(url, Site));

    [Theory]
    [InlineData("https://external.example/path", true)]
    [InlineData("http://external.example/path", true)]
    [InlineData("https://oda.sengineer.workers.dev/path", false)]
    [InlineData("mailto:hello@example.com", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData(null, false)]
    public void OnlyExternalHttpLinksOpenOutside(string? url, bool expected) =>
        Assert.Equal(expected, OdaLink.OpensOutside(url, Site));

    [Theory]
    [InlineData("{\"t\":\"oda\",\"voice\":true,\"unread\":4}", true, 4)]
    [InlineData("{\"t\":\"oda\",\"voice\":false,\"unread\":-2}", false, 0)]
    [InlineData("{\"t\":\"oda\",\"voice\":true,\"unread\":1500}", true, 999)]
    public void ParsesValidStateAndClampsUnread(string json, bool voice, int unread) =>
        Assert.Equal(new OdaState(voice, unread), OdaLink.Parse(json));

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("not-json")]
    [InlineData("{\"t\":\"other\",\"voice\":true,\"unread\":1}")]
    [InlineData("{\"t\":\"oda\",\"voice\":1,\"unread\":1}")]
    [InlineData("{\"t\":\"oda\",\"voice\":true,\"unread\":\"1\"}")]
    [InlineData("{\"t\":\"oda\",\"voice\":true}")]
    public void RejectsMalformedOrIncompleteMessages(string json) => Assert.Null(OdaLink.Parse(json));
}
