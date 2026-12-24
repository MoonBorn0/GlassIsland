namespace GlassIsland.Core.Tests;

public class PetPathTests
{
    [Fact]
    public void Three_tabs_leave_two_symmetric_zones()
    {
        var zones = PetPath.Ground(440, 3 * 36);

        Assert.Equal(2, zones.Count);
        Assert.Equal((20.0, 138.0), zones[0]);
        Assert.Equal((278.0, 396.0), zones[1]);
    }

    [Fact]
    public void Eleven_tabs_leave_no_zone()
    {
        Assert.Empty(PetPath.Ground(440, 11 * 36));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(36)]
    [InlineData(108)]
    [InlineData(144)]
    [InlineData(252)]
    [InlineData(324)]
    [InlineData(360)]
    [InlineData(396)]
    public void Zones_never_overlap_tabs_or_drop_below_minimum_width(double tabsWidth)
    {
        const double width = 440, pet = 24, inset = 20;
        double tabsLeft = (width - tabsWidth) / 2;
        double tabsRight = (width + tabsWidth) / 2;

        var zones = PetPath.Ground(width, tabsWidth, pet, inset);

        foreach (var (left, right) in zones)
        {
            Assert.True(right - left >= 10);
            Assert.True(left >= inset);
            Assert.True(right + pet <= width - inset);
            Assert.True(right + pet <= tabsLeft - 4 || left >= tabsRight + 4);
        }
    }
}
