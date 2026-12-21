using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class IslandScreenTests
{
    sealed record Screen(string Name, bool Primary);
    static readonly Screen[] Screens = [new("DISPLAY2", false), new("DISPLAY1", true)];

    [Theory]
    [InlineData("", "DISPLAY1")]
    [InlineData("display2", "DISPLAY2")]
    [InlineData("DISPLAY3", "DISPLAY1")]
    public void PicksWantedScreenOrPrimary(string wanted, string expected) =>
        Assert.Equal(expected, IslandLayout.PickScreen(Screens, s => s.Name, s => s.Primary, wanted).Name);

    [Fact]
    public void CentersWindowAtTopInDevicePixels()
    {
        Assert.Equal((647, 0, 625, 250), IslandLayout.WindowBounds((0, 0, 1920, 1080), 500, 200, 1.25));
        Assert.Equal((-1530, -200, 500, 200), IslandLayout.WindowBounds((-2560, -200, 2560, 1440), 500, 200, 1));
    }
}
