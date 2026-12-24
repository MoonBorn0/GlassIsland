namespace GlassIsland.Core;

/// <summary>Açık panelde civcivin sekme düğmelerine değmeden gezebileceği zemin aralıkları.</summary>
public static class PetPath
{
    const double Gap = 4, MinZone = 10, WingCycleMs = 240;

    /// <summary>Uçuş süresini yatay ve düşey hıza göre belirler.</summary>
    public static int FlightMs(double distance, double drop) => Math.Max(1100,
        (int)Math.Ceiling(Math.Max(Math.Abs(distance) / 50, Math.Max(0, drop) * Math.PI / (2 * 85)) * 1000));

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
        int count = Math.Max(Math.Max(1, samples), (int)Math.Ceiling(FlightMs(toX - fromX, toY - fromY) / WingCycleMs * 14));
        var points = new List<(double X, double Y)>(count + 1) { (fromX, fromY) };
        double dx = toX - fromX, top = Math.Min(fromY, toY) - rise;
        double beats = FlightMs(dx, toY - fromY) / WingCycleMs;

        for (int i = 1; i < count; i++)
        {
            double t = (double)i / count;
            // Yatayda yumuşak kalkış ve duruş, arada sabit ve ağır hız.
            double s = t < 0.2 ? 3.125 * t * t : t > 0.8 ? 1 - 3.125 * (1 - t) * (1 - t) : (t - 0.1) / 0.8;
            // Önce biraz yükselir, alçaktan çırpınarak gider, sonra yavaşça iner.
            double y = rise <= 0 ? fromY + (toY - fromY) * Ease(t)
                : t < 0.2 ? fromY + (top - fromY) * Ease(t / 0.2)
                : t < 0.78 ? top
                : top + (toY - top) * Ease((t - 0.78) / 0.22);
            // Her kanat vuruşunda gövde hafifçe inip çıkar.
            double bob = 1.6 * Ease(Math.Min(1, Math.Min(t, 1 - t) / 0.15)) * Math.Sin(2 * Math.PI * t * beats);
            points.Add((fromX + dx * s, y + bob));
        }

        points.Add((toX, toY));
        return points;
    }

    static double Ease(double t) => 0.5 - 0.5 * Math.Cos(Math.PI * t);

    /// <summary>Aynı bölgede kısa bir sıçrama için hedef yatay konumu seçer.</summary>
    public static double HopTarget(double x, IReadOnlyList<(double Left, double Right)> zones, int zone, double roll, double jitter)
    {
        if (zones.Count == 0) return x;
        var (left, right) = zones[Math.Clamp(zone, 0, zones.Count - 1)];
        double step = 14 + 20 * Math.Clamp(jitter, 0, 1);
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
