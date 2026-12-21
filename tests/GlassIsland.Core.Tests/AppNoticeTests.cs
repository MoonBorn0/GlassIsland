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
}
