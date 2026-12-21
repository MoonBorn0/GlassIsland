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
}
