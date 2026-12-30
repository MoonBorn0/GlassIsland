using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class VideoMirrorTests
{
    [Theory]
    [InlineData("Title - Chrome", " title ", true)]
    [InlineData("A   long\ttitle", "long title", true)]
    [InlineData("Chrome", "", false)]
    // YouTube adı parçalı harflerle (s + çengel) bildirebiliyor, sekme başlığında ise tek harf var.
    [InlineData("Ta\u015Facak B\u00F6l\u00FCm - YouTube - Google Chrome", "Tas\u0327acak Bo\u0308lu\u0308m", true)]
    [InlineData("Ta\u015Facak - YouTube - Google Chrome", "Tasacak", false)]
    public void MatchesTitles(string window, string media, bool expected) => Assert.Equal(expected, VideoMirror.TitleMatches(window, media));

    [Theory]
    [InlineData("Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic", true, true)]
    [InlineData("Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic", false, false)]
    [InlineData("Chrome", true, false)]
    [InlineData(null, true, false)]
    public void RecognisesMediaPlayerVideos(string? app, bool video, bool expected) => Assert.Equal(expected, VideoMirror.IsPlayerVideo(app, video));

    [Theory]
    [InlineData(4, 9, true)]
    [InlineData(5, 9, false)]
    [InlineData(0, 0, false)]
    public void DetectsCover(int visible, int total, bool expected) => Assert.Equal(expected, VideoMirror.IsCovered(visible, total));

    [Fact]
    public void ClipsOnlyWhenMostVideoIsInsidePage() => Assert.Equal((10, 10, 120, 100), VideoMirror.Clip((0, 0, 120, 100), (10, 10, 120, 120)));

    [Fact]
    public void RejectsSmallAndMostlyOutsideVideos()
    {
        Assert.Null(VideoMirror.Clip((0, 0, 119, 100), (0, 0, 200, 200)));
        Assert.Null(VideoMirror.Clip((0, 0, 200, 100), (151, 0, 300, 100)));
    }

    [Fact]
    public void SnapSelectsSmallestContainingCandidateAndRejectsInvalidOnes()
    {
        var motion = (Left: 100, Top: 100, Right: 300, Bottom: 212);
        var small = (Left: 90, Top: 90, Right: 310, Bottom: 222);
        var big = (Left: 50, Top: 50, Right: 400, Bottom: 300);
        Assert.Equal(small, VideoMirror.Snap(motion, new[] { big, small }, Page));
        Assert.Equal(motion, VideoMirror.Snap(motion, new[] { (0, 0, 1000, 1000), (0, 0, 100, 60), (0, 0, 300, 100) }, Page));
        Assert.Equal(motion, VideoMirror.Snap(motion, Array.Empty<(int, int, int, int)>(), Page));
    }

    static readonly (int, int, int, int) Page = (0, 0, 5000, 5000);

    [Fact]
    public void DoesNotGrowAVideoThatAlreadyFillsMuchOfThePage()
    {
        var video = (200, 120, 840, 480);
        Assert.Equal(video, VideoMirror.Snap(video, new[] { (0, 0, 1100, 650) }, (0, 0, 1100, 650)));
    }

    [Fact]
    public void VideoLayout_FitsAspectAndIgnoresHoverAndFullscreen()
    {
        var (w16, h16) = IslandLayout.VideoSize(16.0 / 9);
        Assert.Equal(360, w16, 4);
        Assert.Equal(202.5, h16, 4);

        var (wBad, hBad) = IslandLayout.VideoSize(double.NaN);
        Assert.Equal((w16, h16), (wBad, hBad));

        var (wTall, hTall) = IslandLayout.VideoSize(0.5);
        Assert.Equal(101.5, wTall, 4);
        Assert.Equal(203, hTall, 4);

        var tallView = new IslandView(IslandViewKind.Video, Video: new VideoInfo("Short", 0.5));
        Assert.False(IslandLayout.IsPanelOpen(IslandViewKind.Video, true));
        Assert.Equal((220.0, 241.0), IslandLayout.SizeFor(tallView, hovered: true, fullscreen: true));
    }

    [Theory]
    [InlineData(1, 120, 1.1)]
    [InlineData(1, -120, 0.9)]
    [InlineData(1, 30, 1.025)] // dokunmatik yüzey küçük adımlar yollar
    [InlineData(1.95, 120, 2)]
    [InlineData(0.65, -120, 0.6)]
    [InlineData(double.NaN, 0, 1)]
    public void VideoScale_StepsWithinLimits(double scale, double delta, double expected) =>
        Assert.Equal(expected, IslandLayout.StepVideoScale(scale, delta), 6);

    [Fact]
    public void VideoScale_GrowsPictureAndIslandAndFitsVideoWindow()
    {
        var (w, h) = IslandLayout.VideoSize(16.0 / 9, 2);
        Assert.Equal((720, 405), (Math.Round(w, 3), Math.Round(h, 3)));
        var view = new IslandView(IslandViewKind.Video, Video: new VideoInfo("Clip", 16.0 / 9));
        Assert.Equal((740.0, 443.0), IslandLayout.SizeFor(view, false, false, videoScale: 2));
        Assert.True(IslandLayout.VideoWindow.Width >= 760 && IslandLayout.VideoWindow.Height >= 452);
    }

    [Fact]
    public void VideoPriority_BeatsAiAndMedia_YieldsToDownload_CarriesWaitingAi_AndIgnoresDnd()
    {
        var t0 = new DateTime(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);
        var m = new IslandStateMachine { DoNotDisturb = true };
        m.SetMedia(new MediaInfo("Clip", "Channel", true), t0);
        m.SetAi(new AiStatus("Claude", AiState.Running, "", 10, t0), t0);
        m.SetVideo(new VideoInfo("Clip", 16.0 / 9));

        var v = m.Current(t0);
        Assert.Equal(IslandViewKind.Video, v.Kind);
        Assert.False(v.Tucked);
        Assert.Null(v.Ai);

        m.SetAi(new AiStatus("Claude", AiState.Waiting, "", 10, t0), t0);
        v = m.Current(t0);
        Assert.Equal(IslandViewKind.Video, v.Kind);
        Assert.Equal("Claude", v.Ai?.Source);

        m.ShowAi = false;
        Assert.Null(m.Current(t0).Ai);

        m.DoNotDisturb = false;
        m.SetDownload(new DownloadInfo("file.zip", 1024, 100, false), t0);
        Assert.Equal(IslandViewKind.Download, m.Current(t0).Kind);
        Assert.Equal(IslandViewKind.Video, m.Current(t0 + IslandStateMachine.PeekDuration).Kind);
    }
}
