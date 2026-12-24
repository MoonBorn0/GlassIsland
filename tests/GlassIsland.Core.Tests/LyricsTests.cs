using System.Net;
using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public sealed class LyricsTests
{
    [Theory]
    [InlineData("Song (Official Video)", "Artist", "Spotify", true, "Song", "Artist")]
    [InlineData("Song - Remastered 2011", "Artist", "Spotify", true, "Song", "Artist")]
    [InlineData("ordinary video", "channel", "chrome", false, null, null)]
    [InlineData("Artist - Song (Official Video)", "channel", "chrome", false, "Song", "Artist")]
    [InlineData("Song", "Artist - Topic", "firefox", false, "Song", "Artist")]
    [InlineData("Song", "Artist", "player", false, null, null)]
    public void QueryPrivacyAndCleanup(string title, string artist, string app, bool music, string? expectedTitle, string? expectedArtist)
    {
        var q = Lyrics.QueryFor(title, artist, app, music);
        Assert.Equal(expectedTitle, q?.Title);
        Assert.Equal(expectedArtist, q?.Artist);
    }

    [Fact]
    public void ParsesStampsAndIndexesBoundaries()
    {
        var lines = Lyrics.Parse("[ar:x]\n[00:01.20][00:02.34]first\n[1:03.456]\n[00:04]");
        Assert.Equal(new[] { "first", "first", "", "" }, lines.Select(x => x.Text));
        Assert.Equal(TimeSpan.FromMilliseconds(1200), lines[0].At);
        Assert.Equal(-1, Lyrics.IndexAt(lines, TimeSpan.FromMilliseconds(1199)));
        Assert.Equal(0, Lyrics.IndexAt(lines, TimeSpan.FromMilliseconds(1200)));
        Assert.Equal(1, Lyrics.IndexAt(lines, TimeSpan.FromSeconds(3)));
        Assert.Equal(2, Lyrics.IndexAt(lines, TimeSpan.FromSeconds(4)));
    }

    [Fact]
    public void MatchesWithinThreeSecondsAndChoosesClosest()
    {
        const string lrc = "[00:01]placeholder";
        Assert.NotNull(Lyrics.ParseGet("{\"duration\":103,\"syncedLyrics\":\"[00:01]placeholder\"}", TimeSpan.FromSeconds(100)));
        Assert.Null(Lyrics.ParseGet("{\"duration\":104,\"syncedLyrics\":\"[00:01]placeholder\"}", TimeSpan.FromSeconds(100)));
        var picked = Lyrics.PickSearch("[{\"duration\":101,\"syncedLyrics\":\"[00:01]far\"},{\"duration\":100,\"syncedLyrics\":\"" + lrc + "\"}]", TimeSpan.FromSeconds(100));
        Assert.Equal("placeholder", picked?.Single().Text);
    }

    sealed class Handler(params Func<HttpRequestMessage, HttpResponseMessage>[] responses) : HttpMessageHandler
    {
        public int Count;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            int i = Count++;
            return Task.FromResult(responses[Math.Min(i, responses.Length - 1)](request));
        }
    }

    static HttpResponseMessage Ok(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json) };

    [Fact]
    public async Task FeedGetSearchCacheAndNetworkFailure()
    {
        var q = new SongQuery("Song & One", "Artist");
        var handler = new Handler(_ => Ok("{\"duration\":100,\"syncedLyrics\":\"[00:01]placeholder\"}"));
        using (var feed = new LyricsFeed(handler))
        {
            Assert.NotNull(await feed.FindAsync(q, TimeSpan.FromSeconds(100), default));
            Assert.NotNull(await feed.FindAsync(q, TimeSpan.FromSeconds(100), default));
            Assert.Equal(1, handler.Count);
        }
        var fallback = new Handler(_ => new(HttpStatusCode.NotFound), _ => Ok("[{\"duration\":100,\"syncedLyrics\":\"[00:01]placeholder\"}]"));
        using (var feed = new LyricsFeed(fallback))
        {
            Assert.NotNull(await feed.FindAsync(q, TimeSpan.FromSeconds(100), default));
            Assert.Equal(2, fallback.Count);
        }
        var failed = new Handler(_ => throw new HttpRequestException());
        using (var feed = new LyricsFeed(failed))
        {
            Assert.Null(await feed.FindAsync(q, TimeSpan.FromSeconds(100), default));
            Assert.Null(await feed.FindAsync(q, TimeSpan.FromSeconds(100), default));
            Assert.Equal(2, failed.Count);
        }
    }
}
