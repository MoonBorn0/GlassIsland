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

    [Theory]
    [InlineData(40, 80, 100, 80, 22)]
    [InlineData(300, 80, 120, 80, 40)]
    [InlineData(208, 4, 120, 80, 0)]
    public void Flight_endpoints_are_exact(double fromX, double fromY, double toX, double toY, double rise)
    {
        var points = PetPath.Flight(fromX, fromY, toX, toY, rise);

        Assert.Equal((fromX, fromY), points[0]);
        Assert.Equal((toX, toY), points[^1]);
    }

    [Theory]
    [InlineData(0, 0, 1100)]
    [InlineData(200, 0, 4000)]
    [InlineData(120, 190, 3512)]
    public void Flight_duration_tracks_distance_and_drop(double distance, double drop, int expected)
        => Assert.Equal(expected, PetPath.FlightMs(distance, drop));

    [Theory]
    [InlineData(34, 12)]
    [InlineData(200, 30)]
    [InlineData(120, 190)]
    public void Flight_speed_stays_slow_and_smooth(double dx, double rise)
    {
        double fromY = rise == 190 ? 4 : 190;
        double toY = rise == 190 ? 194 : fromY;
        int ms = PetPath.FlightMs(dx, toY - fromY);
        var points = PetPath.Flight(0, fromY, dx, toY, rise == 190 ? 0 : rise);
        double dt = (double)ms / (points.Count - 1) / 1000;
        double maxX = 0, maxY = 0, maxD2 = 0;
        for (int i = 1; i < points.Count; i++)
        {
            maxX = Math.Max(maxX, Math.Abs(points[i].X - points[i - 1].X) / dt);
            maxY = Math.Max(maxY, Math.Abs(points[i].Y - points[i - 1].Y) / dt);
            if (i > 1)
                maxD2 = Math.Max(maxD2, Math.Abs((points[i].Y - points[i - 1].Y) - (points[i - 1].Y - points[i - 2].Y)));
        }
        Assert.True(maxX <= 95, $"horizontal {maxX}");
        Assert.True(maxY <= 130, $"vertical {maxY}");
        Assert.True(maxD2 < 1.5, $"second difference {maxD2}");
    }

    [Fact]
    public void Crossing_clears_floor_icons_until_late_descent()
    {
        const double floor = 190;
        var points = PetPath.Flight(0, floor, 200, floor, 34);
        foreach (var point in points.Where(p => p.X >= 30 && p.X <= 160))
            Assert.True(point.Y <= floor - 24, $"y={point.Y} at x={point.X}");
    }

    [Theory]
    [InlineData(40, 100)]
    [InlineData(100, 40)]
    public void Flight_x_keeps_steady_speed_and_no_large_reversal(double fromX, double toX)
    {
        var points = PetPath.Flight(fromX, 80, toX, 80, 22);
        int n = points.Count - 1;
        double dir = Math.Sign(toX - fromX);
        double avgStep = Math.Abs(toX - fromX) / n;
        double furthest = 0;

        for (int i = 1; i <= n; i++)
        {
            double t = (double)i / n;
            double step = (points[i].X - points[i - 1].X) * dir;
            if (t >= 0.2 && t <= 0.8)
                Assert.True(step >= avgStep * 0.2);

            double progress = (points[i].X - fromX) * dir;
            furthest = Math.Max(furthest, progress);
            Assert.True(furthest - progress <= 1.5);
            Assert.True(progress >= -1.5);
        }
    }

    [Theory]
    [InlineData(34, 12)]  // kısa zıplama
    [InlineData(200, 34)] // simgelerin üstünden karşıya
    public void Flight_peak_reaches_top_and_has_no_kink(double dx, double rise)
    {
        var points = PetPath.Flight(40, 80, 40 + dx, 80, rise);
        double top = 80 - rise;
        Assert.InRange(points.Min(p => p.Y), top - 1.7, top); // kanat vuruşu gövdeyi 1,6 px oynatır

        double maxD2X = 0, maxD2Y = 0;
        for (int i = 1; i < points.Count - 1; i++)
        {
            double d2x = Math.Abs((points[i + 1].X - points[i].X) - (points[i].X - points[i - 1].X));
            double d2y = Math.Abs((points[i + 1].Y - points[i].Y) - (points[i].Y - points[i - 1].Y));
            maxD2X = Math.Max(maxD2X, d2x);
            maxD2Y = Math.Max(maxD2Y, d2y);
        }

        Assert.True(maxD2X < 0.75);
        Assert.True(maxD2Y < 0.75);
    }

    [Fact]
    public void HopTarget_stays_within_zone_and_64px_for_many_rolls()
    {
        var zones = PetPath.Ground(440, 3 * 36);
        var narrow = new (double Left, double Right)[] { (20, 50) };

        for (int z = 0; z < zones.Count; z++)
        {
            var (left, right) = zones[z];
            double[] positions = [left, left + 10, (left + right) / 2, right - 10, right];
            foreach (double x in positions)
            {
                for (int r = 0; r < 10; r++)
                {
                    double roll = r / 10.0;
                    for (int j = 0; j <= 4; j++)
                    {
                        double target = PetPath.HopTarget(x, zones, z, roll, j / 4.0);
                        Assert.InRange(target, left, right);
                        Assert.True(Math.Abs(target - x) <= 64.0 + 1e-9);
                    }
                }
            }
        }

        for (int r = 0; r < 10; r++)
        {
            double target = PetPath.HopTarget(35, narrow, 0, r / 10.0, 1.0);
            Assert.InRange(target, 20.0, 50.0);
            Assert.True(Math.Abs(target - 35.0) <= 64.0 + 1e-9);
        }
    }

    [Fact]
    public void CrossTarget_lands_within_24px_of_inner_edge()
    {
        var zones = PetPath.Ground(440, 3 * 36);

        for (int j = 0; j <= 10; j++)
        {
            double jitter = j / 10.0;
            double rightLanding = PetPath.CrossTarget(zones, 0, jitter);
            Assert.InRange(rightLanding, zones[1].Left, zones[1].Left + 24.0);
            Assert.InRange(rightLanding, zones[1].Left, zones[1].Right);

            double leftLanding = PetPath.CrossTarget(zones, 1, jitter);
            Assert.InRange(leftLanding, zones[0].Right - 24.0, zones[0].Right);
            Assert.InRange(leftLanding, zones[0].Left, zones[0].Right);
        }

        var single = new (double Left, double Right)[] { (20, 100) };
        Assert.Equal(60.0, PetPath.CrossTarget(single, 0, 0.7));
    }
}
