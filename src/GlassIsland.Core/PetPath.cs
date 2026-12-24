namespace GlassIsland.Core;

/// <summary>Açık panelde civcivin sekme düğmelerine değmeden gezebileceği zemin aralıkları.</summary>
public static class PetPath
{
    const double Gap = 4, MinZone = 10;

    /// <summary>Civcivin sol kenarının durabileceği yatay aralıklar (en fazla iki bölge).</summary>
    public static IReadOnlyList<(double Left, double Right)> Ground(double width, double tabsWidth, double pet = 24, double inset = 20)
    {
        double tabs = Math.Max(0, tabsWidth);
        var zones = new List<(double Left, double Right)>(2);

        double leftEnd = (width - tabs) / 2 - pet - Gap;
        if (double.IsFinite(inset) && double.IsFinite(leftEnd) && leftEnd - inset >= MinZone)
            zones.Add((inset, leftEnd));

        double rightStart = (width + tabs) / 2 + Gap;
        double rightEnd = width - inset - pet;
        if (double.IsFinite(rightStart) && double.IsFinite(rightEnd) && rightEnd - rightStart >= MinZone)
            zones.Add((rightStart, rightEnd));

        return zones;
    }

    /// <summary>İki nokta arasında eşit zaman adımlı, yumuşak salınımlı uçuş yolu üretir.</summary>
    public static IReadOnlyList<(double X, double Y)> Flight(double fromX, double fromY, double toX, double toY, double rise, int samples = 48)
    {
        int count = Math.Max(1, samples);
        var points = new List<(double X, double Y)>(count + 1) { (fromX, fromY) };
        double dx = toX - fromX;
        double top = Math.Min(fromY, toY) - rise;
        const double peakT = 0.32;

        for (int i = 1; i < count; i++)
        {
            double t = (double)i / count;
            double s = t * t * t * (t * (t * 6 - 15) + 10);
            double sway = 3 * Math.Sin(2 * Math.PI * t) * 4 * t * (1 - t);
            double x = fromX + dx * s + sway;

            double y;
            if (rise > 0)
            {
                if (t < peakT)
                {
                    double u = t / peakT;
                    double ease = 1 - (1 - u) * (1 - u);
                    y = fromY + (top - fromY) * ease;
                }
                else
                {
                    double u = (t - peakT) / (1 - peakT);
                    double ease = 0.5 - 0.5 * Math.Cos(Math.PI * u);
                    y = top + (toY - top) * ease;
                }
            }
            else
            {
                double ease = 0.5 - 0.5 * Math.Cos(Math.PI * t);
                y = fromY + (toY - fromY) * ease;
            }

            points.Add((x, y));
        }

        points.Add((toX, toY));
        return points;
    }

    /// <summary>Aynı bölgede kısa bir sıçrama için hedef yatay konumu seçer.</summary>
    public static double HopTarget(double x, IReadOnlyList<(double Left, double Right)> zones, int zone, double roll, double jitter)
    {
        if (zones.Count == 0) return x;
        var (left, right) = zones[Math.Clamp(zone, 0, zones.Count - 1)];
        double step = 28 + 36 * Math.Clamp(jitter, 0, 1);
        double dir = roll < 0.5 ? -1 : 1;
        double target = x + dir * step;
        if (target < left || target > right)
            target = x - dir * step;
        return Math.Clamp(target, left, right);
    }

    /// <summary>Karşı bölgenin iç kenarına yakın iniş noktasını seçer.</summary>
    public static double CrossTarget(IReadOnlyList<(double Left, double Right)> zones, int zone, double jitter)
    {
        if (zones.Count == 0) return 0;
        if (zones.Count == 1) return (zones[0].Left + zones[0].Right) / 2;
        int curIdx = Math.Clamp(zone, 0, zones.Count - 1);
        int otherIdx = curIdx == 0 ? 1 : 0;
        var current = zones[curIdx];
        var other = zones[otherIdx];
        double offset = 24 * Math.Clamp(jitter, 0, 1);
        return other.Left >= current.Right
            ? Math.Clamp(other.Left + offset, other.Left, other.Right)
            : Math.Clamp(other.Right - offset, other.Left, other.Right);
    }
}
