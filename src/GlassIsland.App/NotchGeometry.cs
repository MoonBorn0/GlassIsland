using System.Windows;
using System.Windows.Media;

namespace GlassIsland.App;

/// <summary>Ekranın üst kenarından çıkan çentik: üstte dışa açılan içbükey kulaklar, altta yuvarlak köşeler.</summary>
internal static class NotchGeometry
{
    /// <param name="outline">false: dolgu ve pencere bölgesi için kapalı şekil; true: üst kenarı çizmeyen kenar ışığı.</param>
    public static PathGeometry Build(double centerX, double width, double height, double maxRadius, double maxEar, bool outline)
    {
        double ear = System.Math.Min(maxEar, height / 3);
        double r = System.Math.Min(System.Math.Min(maxRadius, height - ear), width / 2);
        double left = centerX - width / 2, right = centerX + width / 2;
        var earSize = new Size(ear, ear);
        var corner = new Size(r, r);
        var figure = new PathFigure(new Point(right + ear, 0), new PathSegment[]
        {
            new ArcSegment(new Point(right, ear), earSize, 0, false, SweepDirection.Counterclockwise, true),
            new LineSegment(new Point(right, height - r), true),
            new ArcSegment(new Point(right - r, height), corner, 0, false, SweepDirection.Clockwise, true),
            new LineSegment(new Point(left + r, height), true),
            new ArcSegment(new Point(left, height - r), corner, 0, false, SweepDirection.Clockwise, true),
            new LineSegment(new Point(left, ear), true),
            new ArcSegment(new Point(left - ear, 0), earSize, 0, false, SweepDirection.Counterclockwise, true),
        }, closed: !outline) { IsFilled = !outline };
        var geometry = new PathGeometry(new[] { figure });
        geometry.Freeze();
        return geometry;
    }
}
