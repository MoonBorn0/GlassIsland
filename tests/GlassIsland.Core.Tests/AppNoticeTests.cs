using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class AppNoticeTests
{
    static readonly DateTime Now = new(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void OnlyNotificationsArrivingAfterTheFirstReadAreNew()
    {
        var tracker = new NoticeTracker();
        Assert.Empty(tracker.New(new uint[] { 1, 2 }));
        Assert.Empty(tracker.New(new uint[] { 2 }));
        Assert.Equal(new uint[] { 3, 4 }, tracker.New(new uint[] { 2, 3, 4 }));
        Assert.Empty(tracker.New(new uint[] { 2, 3, 4 }));
        tracker.Reset(); // ayar kapalıyken gelenler sonradan gösterilmez
        Assert.Empty(tracker.New(new uint[] { 4, 5 }));
    }

    [Fact]
    public void ShownOneAfterAnotherAndNeverUnderDoNotDisturb()
    {
        var m = new IslandStateMachine();
        m.ShowNotice(new("Posta", "bir", null));
        m.ShowNotice(new("Posta", "iki", null));
        Assert.Equal("bir", m.Current(Now).Notice!.Body);
        Assert.Equal(IslandViewKind.Notice, m.Current(Now).Kind);
        Assert.Equal("iki", m.Current(Now + IslandStateMachine.NoticeDuration).Notice!.Body);
        m.DismissNotice();
        Assert.Equal(IslandViewKind.Idle, m.Current(Now + IslandStateMachine.NoticeDuration).Kind);

        m.ShowNotice(new("Posta", "üç", null));
        m.DoNotDisturb = true;
        m.ShowNotice(new("Posta", "dört", null));
        Assert.Equal(IslandViewKind.Idle, m.Current(Now).Kind);
        m.DoNotDisturb = false;
        Assert.Equal(IslandViewKind.Idle, m.Current(Now).Kind);
    }

    [Fact]
    public void BurstKeepsTheNewest()
    {
        var m = new IslandStateMachine();
        for (int i = 0; i < 10; i++) m.ShowNotice(new("a", i.ToString(), null));
        Assert.Equal((10 - IslandStateMachine.MaxNotices).ToString(), m.Current(Now).Notice!.Body);
    }

    [Fact]
    public void SingleLineJoinsLinesWithSeparator()
    {
        Assert.Equal("Başlık · Satır 1 · Satır 2", new AppNotice("Posta", "Başlık\nSatır 1\r\n\nSatır 2", null).SingleLine);
        Assert.Equal("En çok Chrome kullanıyor: %42", new AppNotice("Bellek %95 dolu", "En çok Chrome kullanıyor: %42", null, true).SingleLine);
    }

    [Fact]
    public void HeldNoticeStaysPastDurationAndLeavesTwoSecondsAfterRelease()
    {
        var m = new IslandStateMachine();
        m.ShowNotice(new("Posta", "bir", null));
        Assert.Equal(IslandViewKind.Notice, m.Current(Now).Kind);

        m.HoldNotice(true, Now.AddSeconds(3));
        var release = Now + IslandStateMachine.NoticeDuration + TimeSpan.FromSeconds(10);
        Assert.Equal("bir", m.Current(release).Notice!.Body);

        m.HoldNotice(false, release);
        Assert.Equal("bir", m.Current(release + IslandStateMachine.NoticeReleaseDuration - TimeSpan.FromMilliseconds(100)).Notice!.Body);
        Assert.Equal(IslandViewKind.Idle, m.Current(release + IslandStateMachine.NoticeReleaseDuration).Kind);
    }

    [Fact]
    public void HigherPriorityViewWinsWhileNoticeIsHeld()
    {
        var m = new IslandStateMachine();
        m.ShowNotice(new("Posta", "bir", null));
        m.Current(Now);
        m.HoldNotice(true, Now.AddSeconds(2));

        var at = Now.AddSeconds(10);
        m.ShowLevel(LevelKind.Volume, 0.5, at);
        Assert.Equal(IslandViewKind.Level, m.Current(at).Kind);
        Assert.Equal(IslandViewKind.Notice, m.Current(at + IslandStateMachine.LevelDuration).Kind);
    }

    [Fact]
    public void DismissWhileHeldWorksAndNextGetsFullDuration()
    {
        var m = new IslandStateMachine();
        m.ShowNotice(new("Posta", "bir", null));
        m.ShowNotice(new("Posta", "iki", null));
        Assert.Equal("bir", m.Current(Now).Notice!.Body);

        m.HoldNotice(true, Now.AddSeconds(2));
        var click = Now.AddSeconds(10);
        Assert.Equal("bir", m.Current(click).Notice!.Body);

        m.DismissNotice();
        Assert.Equal("iki", m.Current(click).Notice!.Body);
        Assert.Equal("iki", m.Current(click + IslandStateMachine.NoticeDuration - TimeSpan.FromMilliseconds(100)).Notice!.Body);
        Assert.Equal(IslandViewKind.Idle, m.Current(click + IslandStateMachine.NoticeDuration).Kind);
    }

    [Fact]
    public void ReleasedNoticeGivesNextFullDurationAndBurstDoesNotReplaceHeld()
    {
        var m = new IslandStateMachine();
        m.ShowNotice(new("Posta", "bir", null));
        m.ShowNotice(new("Posta", "iki", null));
        m.Current(Now);
        m.HoldNotice(true, Now.AddSeconds(1));

        var release = Now.AddSeconds(10);
        Assert.Equal("bir", m.Current(release).Notice!.Body);
        m.HoldNotice(false, release);
        var nextAt = release + IslandStateMachine.NoticeReleaseDuration;
        Assert.Equal("iki", m.Current(nextAt).Notice!.Body);
        Assert.Equal("iki", m.Current(nextAt + IslandStateMachine.NoticeDuration - TimeSpan.FromMilliseconds(100)).Notice!.Body);
        Assert.Equal(IslandViewKind.Idle, m.Current(nextAt + IslandStateMachine.NoticeDuration).Kind);

        m.ShowNotice(new("Posta", "tutulan", null));
        m.Current(nextAt);
        m.HoldNotice(true, nextAt);
        for (int i = 0; i < 10; i++) m.ShowNotice(new("a", i.ToString(), null));
        Assert.Equal("tutulan", m.Current(nextAt.AddSeconds(10)).Notice!.Body);
    }
}
