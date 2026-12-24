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
}
