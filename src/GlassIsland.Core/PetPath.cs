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
}
