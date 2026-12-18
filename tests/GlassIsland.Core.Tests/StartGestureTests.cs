using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class StartGestureTests
{
    [Theory]
    [InlineData(0x5B)]
    [InlineData(0x5C)]
    public void TapAndRepeat_OpenOnceOnRelease(int win)
    {
        var gesture = new StartGesture();
        Assert.False(gesture.Update(win, false));
        Assert.False(gesture.Update(win, true));
        Assert.False(gesture.Update(win, true));
        Assert.True(gesture.Update(win, false));
        Assert.False(gesture.Update(win, false));
    }

    [Theory]
    [InlineData(0x45)]
    [InlineData(0x4C)]
    [InlineData(0x09)]
    [InlineData(0x5C)]
    [InlineData(0xA0)]
    public void ChordsDoNotOpenStartOrBreakNextTap(int other)
    {
        var gesture = new StartGesture();
        gesture.Update(0x5B, true);
        Assert.False(gesture.Update(other, true));
        Assert.False(gesture.Update(other, false));
        gesture.Update(0x5B, true);
        Assert.False(gesture.Update(0x5B, false));
        gesture.Update(0x5B, true);
        Assert.True(gesture.Update(0x5B, false));
    }

    [Fact]
    public void ExistingModifierIsRespected()
    {
        var gesture = new StartGesture();
        gesture.Update(0x5B, true, true);
        Assert.False(gesture.Update(0x5B, false));
    }
}
