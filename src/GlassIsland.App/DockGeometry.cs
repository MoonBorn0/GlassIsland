using System;
using System.Windows;
using System.Windows.Media;

namespace GlassIsland.App;

/// <summary>Altta ortada yüzen cam dock çubuğunun tek karelik yerleşim hesabı.</summary>
internal readonly record struct DockGeometryLayout(
    double DockX,
    double DockY,
    double DockWidth,
    double DockHeight,
    double CornerRadius);

/// <summary>
/// Yüzen dock çubuğunun yuvarlak dikdörtgen geometrisini ve ekran altı hizalamasını üretir.
/// </summary>
internal static class DockGeometry
{
    public const double WindowHeight = 140.0;
    public const double DockHeight = 56.0;
    public const double BottomMargin = 8.0;
    public const double CornerRadius = 18.0;
    public const double MinDockWidth = 360.0;
    public const double ScreenHorizontalMargin = 80.0;

    public static double MaxDockWidthFor(double canvasWidth)
    {
        double available = Math.Max(MinDockWidth, canvasWidth - ScreenHorizontalMargin);
        return Math.Min(available, Math.Max(2.0, canvasWidth));
    }

    public static DockGeometryLayout ComputeLayout(double canvasWidth, double canvasHeight, double dockWidth)
    {
        double safeCanvasW = Math.Max(2.0, canvasWidth);
        double safeCanvasH = Math.Max(2.0, canvasHeight);

        double maxW = MaxDockWidthFor(safeCanvasW);
        double minW = Math.Min(MinDockWidth, maxW);
        double w = Math.Clamp(dockWidth, minW, maxW);
        double h = Math.Min(DockHeight, safeCanvasH);
        double x = (safeCanvasW - w) / 2.0;
        double y = Math.Max(0.0, safeCanvasH - BottomMargin - h);
        double r = Math.Min(CornerRadius, Math.Min(w, h) / 2.0);

        return new DockGeometryLayout(x, y, w, h, r);
    }

    public static PathGeometry BuildGeometry(in DockGeometryLayout layout)
    {
        double x = layout.DockX;
        double y = layout.DockY;
        double w = Math.Max(2.0, layout.DockWidth);
        double h = Math.Max(2.0, layout.DockHeight);
        double r = Math.Clamp(layout.CornerRadius, 0.0, Math.Min(w, h) / 2.0);

        double right = x + w;
        double bottom = y + h;
        var sz = new Size(r, r);

        var segs = new PathSegmentCollection(8)
        {
            new LineSegment(new Point(right - r, y), isStroked: true),
            new ArcSegment(new Point(right, y + r), sz, 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true),
        };
        if (h > 2.0 * r + 0.01)
            segs.Add(new LineSegment(new Point(right, bottom - r), isStroked: true));
        segs.Add(new ArcSegment(new Point(right - r, bottom), sz, 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true));
        segs.Add(new LineSegment(new Point(x + r, bottom), isStroked: true));
        segs.Add(new ArcSegment(new Point(x, bottom - r), sz, 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true));
        if (h > 2.0 * r + 0.01)
            segs.Add(new LineSegment(new Point(x, y + r), isStroked: true));
        segs.Add(new ArcSegment(new Point(x + r, y), sz, 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true));

        var fig = new PathFigure(new Point(x + r, y), segs, closed: true) { IsFilled = true };
        var geo = new PathGeometry(new[] { fig });
        geo.Freeze();
        return geo;
    }
}
