using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class DownloadTests
{
    static readonly DateTime Now = new(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
    static DateTime At(double seconds) => Now.AddSeconds(seconds);

    [Theory]
    [InlineData("film.mkv.crdownload", "film.mkv")]
    [InlineData("a.zip.PART", "a.zip")]
    [InlineData("a.zip.opdownload", "a.zip")]
    [InlineData("a.zip.partial", "a.zip")]
    [InlineData("Doğrulanmadı 123.crdownload", "Doğrulanmadı 123")]
    [InlineData("a.zip", null)]
    [InlineData("0f.glassisland-part", null)]
    [InlineData(".part", null)]
    public void KnowsBrowserPartialFiles(string file, string? name) => Assert.Equal(name, DownloadTracker.NameOf(file));

    [Fact]
    public void FollowsAChromeDownloadToItsFinalName()
    {
        var t = new DownloadTracker();
        t.Add("Unconfirmed 1.crdownload");
        t.Size("Unconfirmed 1.crdownload", 1000, At(0));
        Assert.Null(t.Renamed("Unconfirmed 1.crdownload", "oyun.zip.crdownload", 0));
        t.Size("oyun.zip.crdownload", 3000, At(1));
        t.Size("oyun.zip.crdownload", 5000, At(2));
        var d = t.Current(At(2))!;
        Assert.Equal(("oyun.zip", 5000L, 2000L, false), (d.Name, d.Bytes, d.BytesPerSecond, d.Done));
        var done = t.Renamed("oyun.zip.crdownload", "oyun (1).zip", 6000);
        Assert.Equal(("oyun (1).zip", 6000L, true), (done!.Name, done.Bytes, done.Done));
        Assert.Null(t.Current(At(3)));
        Assert.False(t.Any);
    }

    [Fact]
    public void AbandonedPausedAndCancelledDownloadsAreSilent()
    {
        var t = new DownloadTracker();
        // Eskiden kalmış dosya: boyu hiç değişmiyor.
        for (int s = 0; s < 5; s++) t.Size("eski.iso.crdownload", 700, At(s));
        Assert.Null(t.Current(At(5)));
        t.Size("yeni.iso.crdownload", 1, At(5));
        t.Size("yeni.iso.crdownload", 9, At(6));
        Assert.Equal("yeni.iso", t.Current(At(6))!.Name);
        Assert.Null(t.Current(At(6) + DownloadTracker.QuietAfter));
        t.Removed("yeni.iso.crdownload");
        Assert.Null(t.Current(At(7)));
        Assert.Null(t.Renamed("rapor.docx", "rapor2.docx", 5));
        // Firefox: yer tutucu dosya indirme sayılmaz.
        t.Add("a.zip");
        Assert.Equal(new[] { "eski.iso.crdownload" }, t.Files);
    }

    [Theory]
    [InlineData(0, "0 KB")]
    [InlineData(1, "1 KB")]
    [InlineData(300 * 1024, "300 KB")]
    [InlineData(1024 * 1024 - 1, "1 MB")]
    [InlineData(12_900_000, "12,3 MB")]
    [InlineData(250L * 1024 * 1024, "250 MB")]
    [InlineData(1288490189, "1,2 GB")]
    public void SizeText(long bytes, string text) => Assert.Equal(text, DownloadTracker.SizeText(bytes));

    [Fact]
    public void CardsPeekAndTheIdleIslandKeepsTheSize()
    {
        var m = new IslandStateMachine();
        var going = new DownloadInfo("a.zip", 10, 0, false);
        m.SetDownload(going, Now);
        Assert.Equal((IslandViewKind.Download, going), (m.Current(Now).Kind, m.Current(Now).DownloadCard));
        m.SetDownload(going with { Bytes = 20 }, At(4));
        Assert.Equal(20, m.Current(At(4)).DownloadCard!.Bytes);
        var idle = m.Current(Now + IslandStateMachine.PeekDuration);
        Assert.Equal((IslandViewKind.Idle, 20L), (idle.Kind, idle.Download!.Bytes));
        m.SetDownload(null, At(9));
        m.DownloadFinished(going with { Done = true }, At(9));
        Assert.True(m.Current(At(9)).DownloadCard!.Done);
        m.DismissDownload();
        Assert.Equal((IslandViewKind.Idle, null), (m.Current(At(9)).Kind, m.Current(At(9)).Download));

        m.DoNotDisturb = true;
        m.SetDownload(going, At(20));
        Assert.Equal((IslandViewKind.Idle, going), (m.Current(At(20)).Kind, m.Current(At(20)).Download));
        m.DownloadFinished(going with { Done = true }, At(21));
        Assert.Equal(IslandViewKind.Idle, m.Current(At(21)).Kind);
    }
}
