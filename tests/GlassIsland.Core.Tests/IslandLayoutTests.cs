namespace GlassIsland.Core.Tests;

public class IslandLayoutTests
{
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(1.75)]
    [InlineData(2.0)]
    public void Content_center_stays_on_one_pixel_while_the_notch_grows(double scale)
    {
        const double center = 250;
        double expected = Math.Floor(center * scale);
        for (double w = 150; w <= IslandLayout.PanelWidth; w += 0.37)
        {
            var (left, width) = IslandLayout.CenteredSpan(center, w, scale);
            Assert.Equal(expected, (left + width / 2) * scale, 6);
            Assert.Equal(Math.Round(left * scale), left * scale, 6);
            Assert.True(Math.Abs(width - w) * scale <= 1.000001);
        }
    }

    [Fact]
    public void Notice_grows_only_when_hovered_and_clamps_to_limits()
    {
        var notice = new IslandView(IslandViewKind.Notice, Notice: new("Posta", "metin", null));
        Assert.Equal((IslandLayout.NoticeWidth, IslandLayout.NoticeHeight), IslandLayout.SizeFor(notice, false, false));
        Assert.Equal((IslandLayout.NoticeWidth, IslandLayout.NoticeHeight), IslandLayout.SizeFor(notice, true, false));
        Assert.Equal((IslandLayout.NoticeWidth, IslandLayout.NoticeHeight), IslandLayout.SizeFor(notice, true, false, noticeHeight: 40));
        Assert.Equal((IslandLayout.NoticeWidth, IslandLayout.NoticeHeight), IslandLayout.SizeFor(notice, false, false, noticeHeight: 140));
        Assert.Equal((IslandLayout.NoticeWidth, 140.0), IslandLayout.SizeFor(notice, true, false, noticeHeight: 140));
        Assert.Equal((IslandLayout.NoticeWidth, IslandLayout.MaxNoticeHeight), IslandLayout.SizeFor(notice, true, false, noticeHeight: 500));
        Assert.Equal((IslandLayout.NoticeWidth, IslandLayout.NoticeHeight), IslandLayout.SizeFor(notice, true, false, noticeHeight: double.NaN));
    }

    [Fact]
    public void Idle_widens_for_playing_media_only_outside_fullscreen()
    {
        var plain = IslandLayout.SizeFor(new IslandView(IslandViewKind.Idle), false, false);
        var playing = new IslandView(IslandViewKind.Idle, Media: new MediaInfo("Parça", "Sanatçı", IsPlaying: true));
        var paused = new IslandView(IslandViewKind.Idle, Media: new MediaInfo("Parça", "Sanatçı", IsPlaying: false));

        Assert.Equal((plain.Width + 30, plain.Height), IslandLayout.SizeFor(playing, false, false));
        Assert.Equal(plain, IslandLayout.SizeFor(paused, false, false));
        Assert.Equal((56.0, 6.0), IslandLayout.SizeFor(playing, false, fullscreen: true));
    }

    [Fact]
    public void Media_with_lyrics_widens_and_keeps_secondary_space()
    {
        var media = new MediaInfo("Parça", "Sanatçı", IsPlaying: true);
        var ai = new AiStatus("Claude", AiState.Running, "", 100, DateTime.UtcNow);
        var plain = new IslandView(IslandViewKind.Media, Media: media, Lyrics: true);
        var withSecondary = plain with { Secondary = new IslandSecondary(Ai: ai) };

        Assert.Equal((400.0, 40.0), IslandLayout.SizeFor(plain, false, false));
        Assert.Equal((434.0, 40.0), IslandLayout.SizeFor(withSecondary, false, false));
    }

    [Fact]
    public void Open_panel_is_taller_when_panel_lyrics_are_shown()
    {
        var view = new IslandView(IslandViewKind.Media, Media: new MediaInfo("Parça", "Sanatçı", IsPlaying: true));

        Assert.Equal((IslandLayout.PanelWidth, IslandLayout.PanelHeight), IslandLayout.SizeFor(view, hovered: true, fullscreen: false));
        Assert.Equal((IslandLayout.PanelWidth, IslandLayout.PanelHeight + IslandLayout.LyricsHeight),
            IslandLayout.SizeFor(view, hovered: true, fullscreen: false, panelLyrics: true));
    }

    [Fact]
    public void Tuck_keeps_playing_lyrics_and_moves_running_ai_to_secondary()
    {
        var playing = new MediaInfo("Parça", "Sanatçı", IsPlaying: true);
        var paused = playing with { IsPlaying = false };
        var ai = new AiStatus("Claude", AiState.Running, "", 100, DateTime.UtcNow);

        var withoutLyrics = IslandLayout.Tuck(new IslandView(IslandViewKind.Media, Media: playing, Tucked: true), playing, lyrics: false);
        Assert.Equal(IslandViewKind.Idle, withoutLyrics.Kind);
        Assert.False(withoutLyrics.Lyrics);
        Assert.Null(withoutLyrics.Secondary);
        Assert.Equal(playing, withoutLyrics.Media);

        var withLyrics = IslandLayout.Tuck(new IslandView(IslandViewKind.Media, Media: playing, Tucked: true), playing, lyrics: true);
        Assert.Equal(IslandViewKind.Media, withLyrics.Kind);
        Assert.True(withLyrics.Lyrics);
        Assert.Equal(playing, withLyrics.Media);
        Assert.Null(withLyrics.Secondary);

        var whilePaused = IslandLayout.Tuck(new IslandView(IslandViewKind.Media, Media: paused, Tucked: true), paused, lyrics: true);
        Assert.Equal(IslandViewKind.Idle, whilePaused.Kind);
        Assert.False(whilePaused.Lyrics);
        Assert.Null(whilePaused.Secondary);

        var runningAi = IslandLayout.Tuck(
            new IslandView(IslandViewKind.Ai, Ai: ai, Secondary: new IslandSecondary(Media: playing), Tucked: true),
            playing,
            lyrics: true);
        Assert.Equal(IslandViewKind.Media, runningAi.Kind);
        Assert.True(runningAi.Lyrics);
        Assert.Equal(playing, runningAi.Media);
        Assert.Equal(new IslandSecondary(Ai: ai), runningAi.Secondary);
    }

    [Fact]
    public void Media_widens_for_pet_in_plain_and_lyrics_views()
    {
        var media = new MediaInfo("Parça", "Sanatçı", IsPlaying: true);
        var plain = new IslandView(IslandViewKind.Media, Media: media);
        var lyrics = plain with { Lyrics = true };

        Assert.Equal((300.0, 40.0), IslandLayout.SizeFor(plain, false, false, pet: false));
        Assert.Equal((332.0, 40.0), IslandLayout.SizeFor(plain, false, false, pet: true));
        Assert.Equal((400.0, 40.0), IslandLayout.SizeFor(lyrics, false, false, pet: false));
        Assert.Equal((432.0, 40.0), IslandLayout.SizeFor(lyrics, false, false, pet: true));
    }

    [Fact]
    public void Countdown_widens_idle_by_148_pixels()
    {
        var plain = IslandLayout.SizeFor(new IslandView(IslandViewKind.Idle), false, false);
        var countdown = new IslandView(IslandViewKind.Idle, Countdown: new Countdown("Fizik", "30 dk", true));
        Assert.Equal((plain.Width + 148, plain.Height), IslandLayout.SizeFor(countdown, false, false));
    }
}
