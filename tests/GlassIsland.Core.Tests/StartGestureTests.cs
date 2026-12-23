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
        Assert.False(gesture.Update(win, true, repeat: true));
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
        gesture.Update(0x5B, true, repeat: true);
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

    /// <summary>Hızlı yazarken: önceki harf, Windows tuşuna basıldıktan sonra bırakılır.</summary>
    [Fact]
    public void ReleasingAnEarlierKeyIsNotAChord()
    {
        var gesture = new StartGesture();
        gesture.Update(0x45, true);
        gesture.Update(0x5B, true);
        gesture.Update(0x45, false);
        Assert.True(gesture.Update(0x5B, false));
    }

    /// <summary>Win+L ya da yönetici penceresi: Windows tuşunun bırakıldığı görülmez, sonraki basış yine açmalı.</summary>
    [Fact]
    public void AMissedReleaseDoesNotSwallowTheNextTap()
    {
        var gesture = new StartGesture();
        gesture.Update(0x5B, true);
        gesture.Update(0x4C, true);
        gesture.Update(0x5B, true, repeat: false);
        Assert.True(gesture.Update(0x5B, false));
    }

    [Fact]
    public void RepeatWhileHeldKeepsTheChord()
    {
        var gesture = new StartGesture();
        gesture.Update(0x5B, true);
        gesture.Update(0x45, true);
        gesture.Update(0x5B, true, repeat: true);
        Assert.False(gesture.Update(0x5B, false));
    }
}
