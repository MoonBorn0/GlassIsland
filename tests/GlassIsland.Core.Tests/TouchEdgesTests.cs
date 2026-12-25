using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class TouchEdgesTests
{
    static TouchContact C(int id, double x, double y, bool confident = true) => new(id, x, y, confident);
    static TouchEdgeEvent? Feed(TouchEdgeTracker t, long ms, params TouchContact[] contacts) => t.Feed(contacts, false, ms);

    [Fact]
    public void ZonesAndStartMoveEnd_AreBasedOnLanding()
    {
        var t = new TouchEdgeTracker(122, 77);
        Assert.Null(Feed(t, 0, C(1, 115, 40)));
        Assert.True(t.Holding);
        Assert.Equal(new(TouchEdgePhase.Start, TouchEdgeAction.Volume), Feed(t, 10, C(1, 115, 36)));
        Assert.Equal(new(TouchEdgePhase.Move, TouchEdgeAction.Volume, 4d / 77), Feed(t, 20, C(1, 115, 32)));
        Assert.Equal(new(TouchEdgePhase.End, TouchEdgeAction.Volume), Feed(t, 30));
        Assert.False(t.Holding);
        Assert.Null(Feed(t, 40, C(2, 4, 40)));
        Assert.Equal(new(TouchEdgePhase.Start, TouchEdgeAction.Brightness), Feed(t, 50, C(2, 4, 44)));
        Assert.Equal(new(TouchEdgePhase.Move, TouchEdgeAction.Brightness, -2d / 77), Feed(t, 60, C(2, 4, 46)));
    }

    [Fact]
    public void FullHeightDragSumsToOne()
    {
        var t = new TouchEdgeTracker(122, 77);
        Feed(t, 0, C(1, 120, 75));
        Feed(t, 1, C(1, 120, 71));
        double sum = 0;
        for (int y = 70; y >= 0; y -= 1) sum += Feed(t, 2 + 75 - y, C(1, 120, y))?.Delta ?? 0;
        Assert.Equal(71d / 77, sum, 10);
    }

    [Fact]
    public void SeekAndSideCornerPrecedence()
    {
        var t = new TouchEdgeTracker(122, 77);
        Assert.Null(Feed(t, 0, C(1, 60, 70)));
        Assert.Equal(new(TouchEdgePhase.Start, TouchEdgeAction.Seek), Feed(t, 1, C(1, 64, 70)));
        Assert.Equal(new(TouchEdgePhase.Move, TouchEdgeAction.Seek, 4d / 122), Feed(t, 2, C(1, 68, 70)));
        Assert.Equal(new(TouchEdgePhase.End, TouchEdgeAction.Seek), Feed(t, 3));
        Feed(t, 10, C(2, 120, 75));
        Assert.Equal(new(TouchEdgePhase.Start, TouchEdgeAction.Volume), Feed(t, 11, C(2, 120, 71)));
    }

    [Fact]
    public void BottomTapAndTopRightDoubleTap()
    {
        var t = new TouchEdgeTracker(122, 77);
        Feed(t, 0, C(1, 60, 72));
        Assert.Equal(new(TouchEdgePhase.Tap, TouchEdgeAction.PlayPause), Feed(t, 100));
        Feed(t, 200, C(2, 115, 8));
        Assert.Equal(new(TouchEdgePhase.FirstTap, TouchEdgeAction.Mute), Feed(t, 250));
        Feed(t, 300, C(3, 115, 8));
        Assert.Equal(new(TouchEdgePhase.Tap, TouchEdgeAction.Mute), Feed(t, 350));
        Feed(t, 400, C(4, 115, 8));
        Assert.Equal(new(TouchEdgePhase.FirstTap, TouchEdgeAction.Mute), Feed(t, 450)); // üçüncü dokunma yeni çift başlatır
        Feed(t, 851, C(5, 115, 8));
        Assert.Equal(new(TouchEdgePhase.FirstTap, TouchEdgeAction.Mute), Feed(t, 900)); // 400 ms geçti
        Feed(t, 1000, C(6, 60, 72));
        Assert.Null(Feed(t, 1251)); // uzun basış dokunma değildir
    }

    [Fact]
    public void SlidingDownFromTheCornerIsVolumeAndHoldsTheCursor()
    {
        var t = new TouchEdgeTracker(122, 77);
        Feed(t, 0, C(1, 118, 5));
        Assert.True(t.Holding);
        Assert.Equal(new(TouchEdgePhase.Start, TouchEdgeAction.Volume), Feed(t, 10, C(1, 118, 9)));
        Assert.True(t.Holding);
        Assert.Equal(-11d / 77, Feed(t, 20, C(1, 118, 20))!.Value.Delta, 10);
        Assert.Equal(TouchEdgePhase.End, Feed(t, 30)!.Value.Phase);
        Assert.False(t.Holding);
    }

    [Fact]
    public void MovementNeedsThreeMmAndAxisDominance()
    {
        var t = new TouchEdgeTracker(122, 77);
        Feed(t, 0, C(1, 120, 40));
        Assert.Null(Feed(t, 10, C(1, 120, 38)));
        Assert.Equal(new(TouchEdgePhase.Start, TouchEdgeAction.Volume), Feed(t, 20, C(1, 120, 36.9)));
        Feed(t, 30);
        Feed(t, 40, C(2, 120, 40));
        Assert.Null(Feed(t, 50, C(2, 117, 37)));
        Assert.False(t.Holding);
    }

    [Fact]
    public void SlowTinyStepsCanClaimAndFirstMoveStartsAtClaimPoint()
    {
        var t = new TouchEdgeTracker(122, 77);
        Feed(t, 0, C(1, 120, 40));
        Assert.Null(Feed(t, 100, C(1, 120, 39.5)));
        Assert.Null(Feed(t, 200, C(1, 120, 39)));
        Assert.Null(Feed(t, 300, C(1, 120, 38.5)));
        Assert.Equal(new(TouchEdgePhase.Start, TouchEdgeAction.Volume), Feed(t, 400, C(1, 120, 37)));
        Assert.Equal(new(TouchEdgePhase.Move, TouchEdgeAction.Volume, 2d / 77), Feed(t, 500, C(1, 120, 35)));
    }

    [Fact]
    public void InvalidInputRejectsUntilEmpty_AndClaimedGestureEndsOnce()
    {
        var t = new TouchEdgeTracker(122, 77);
        Feed(t, 0, C(1, 120, 40));
        Assert.Null(t.Feed([C(1, 120, 40), C(2, 110, 40)], false, 1));
        Assert.Null(Feed(t, 2, C(1, 120, 36)));
        Assert.Null(Feed(t, 3));
        Feed(t, 4, C(3, 120, 40));
        Assert.Equal(new(TouchEdgePhase.Start, TouchEdgeAction.Volume), Feed(t, 5, C(3, 120, 36)));
        Assert.Equal(new(TouchEdgePhase.End, TouchEdgeAction.Volume), t.Feed([C(3, 120, 30)], true, 6));
        Assert.Null(Feed(t, 7, C(3, 120, 20)));
        Assert.Null(Feed(t, 8));
    }

    [Fact]
    public void IdChangeConfidenceAndClickReject()
    {
        var t = new TouchEdgeTracker(122, 77);
        Feed(t, 0, C(1, 120, 40));
        Assert.Null(Feed(t, 1, C(1, 120, 39)));
        Assert.Null(Feed(t, 2, C(2, 120, 35)));
        Assert.Null(Feed(t, 3));
        Feed(t, 4, C(3, 120, 40));
        Assert.Null(Feed(t, 5, C(3, 120, 36, false)));
        Assert.Null(Feed(t, 6));
        Feed(t, 7, C(4, 120, 40));
        Assert.Null(t.Feed([C(4, 120, 40)], true, 8));
    }

    [Fact]
    public void MiddleCrossingTwoFingersAndRestingThumbDoNothing()
    {
        var t = new TouchEdgeTracker(122, 77);
        Feed(t, 0, C(1, 60, 40));
        Assert.Null(Feed(t, 20, C(1, 118, 40)));
        Assert.Null(Feed(t, 30));
        Feed(t, 40, C(2, 120, 40));
        Assert.Null(t.Feed([C(2, 120, 40), C(3, 110, 40)], false, 50));
        Assert.Null(Feed(t, 60));
        Feed(t, 70, C(4, 120, 40));
        Assert.True(t.Holding);
        Assert.Null(Feed(t, 671, C(4, 120, 40)));
        Assert.False(t.Holding);
    }

    [Fact]
    public void CornerOutsideRightStripRejectsSlideAndEmptyCallsAreSafe()
    {
        var t = new TouchEdgeTracker(122, 77);
        Assert.Null(Feed(t, 0));
        Feed(t, 1, C(1, 109, 10));
        Assert.Null(Feed(t, 2, C(1, 109, 6)));
        Assert.False(t.Holding);
        Assert.Null(Feed(t, 3));
        Feed(t, 4, C(2, 109, 10));
        Assert.Null(Feed(t, 5, C(2, 109, 6)));
        Assert.Null(Feed(t, 6, C(2, 109, 2)));
    }

    [Fact]
    public void LongSessionKeepsGesturesIndependent()
    {
        var t = new TouchEdgeTracker(122, 77);
        long now = 0;
        for (int i = 0; i < 20; i++)
        {
            double y = 40;
            Feed(t, now++, C(i, 120, y));
            Assert.Equal(new(TouchEdgePhase.Start, TouchEdgeAction.Volume), Feed(t, now++, C(i, 120, y - 4)));
            Assert.Equal(new(TouchEdgePhase.Move, TouchEdgeAction.Volume, 2d / 77), Feed(t, now++, C(i, 120, y - 6)));
            Assert.Equal(new(TouchEdgePhase.End, TouchEdgeAction.Volume), Feed(t, now++));
        }
    }

    static TouchEdgeTracker Without(params TouchEdgeAction[] off) => new(122, 77, a => !off.Contains(a));

    [Theory]
    [InlineData(TouchEdgeAction.Volume, 120, 40)]
    [InlineData(TouchEdgeAction.Brightness, 4, 40)]
    [InlineData(TouchEdgeAction.Seek, 60, 72)]
    [InlineData(TouchEdgeAction.Mute, 110, 8)]
    public void DisabledEdge_LeavesTheCursorAlone(TouchEdgeAction off, double x, double y)
    {
        var t = Without(off);
        Assert.Null(Feed(t, 0, C(1, x, y)));
        Assert.False(t.Holding);
        Assert.Null(Feed(t, 50));
    }

    [Fact]
    public void CornerAndRightEdge_AreSwitchedSeparately()
    {
        var noMute = Without(TouchEdgeAction.Mute);
        Feed(noMute, 0, C(1, 120, 10));
        Assert.Equal(new(TouchEdgePhase.Start, TouchEdgeAction.Volume), Feed(noMute, 10, C(1, 120, 6)));
        Feed(noMute, 20);
        Feed(noMute, 30, C(2, 120, 10));
        Assert.Null(Feed(noMute, 60));

        var noVolume = Without(TouchEdgeAction.Volume);
        Feed(noVolume, 0, C(1, 120, 10));
        Assert.Null(Feed(noVolume, 10, C(1, 120, 6)));
        Assert.False(noVolume.Holding);
        Feed(noVolume, 20);
        Feed(noVolume, 30, C(2, 120, 10));
        Assert.Equal(new(TouchEdgePhase.FirstTap, TouchEdgeAction.Mute), Feed(noVolume, 60));
    }

    [Fact]
    public void AssemblerHandlesOneTwoThreeFingersAndLostReports()
    {
        var a = new TouchFrameAssembler();
        Assert.Null(a.Add(0, C(0, 0, 0), true));
        Assert.Single(a.Add(1, C(1, 1, 1), true)!);
        Assert.Null(a.Add(2, C(2, 2, 2), true));
        Assert.Equal(2, a.Add(0, C(3, 3, 3), true)!.Count);
        Assert.Null(a.Add(3, C(4, 4, 4), true));
        Assert.Null(a.Add(0, C(99, 0, 0), false));
        Assert.Equal(new[] { C(4, 4, 4), C(6, 6, 6) }, a.Add(0, C(6, 6, 6), true));
        Assert.Single(a.Add(1, C(7, 7, 7), true)!);
        Assert.Null(a.Add(3, C(8, 8, 8), true));
        Assert.Null(a.Add(0, C(9, 9, 9), true));
        Assert.Equal(3, a.Add(0, C(10, 10, 10), true)!.Count);
    }
}
