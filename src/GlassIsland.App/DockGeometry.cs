using System;
using System.Windows;
using System.Windows.Media;

using GlassIsland.Core;

namespace GlassIsland.App;

internal readonly record struct DockMetrics(double Height, double Bottom, double Radius, double Padding, double HandleWidth);

/// <summary>Altta ortada yüzen cam dock çubuğunun tek karelik yerleşim hesabı.</summary>
internal readonly record struct DockGeometryLayout(
    double DockX,
    double DockY,
    double DockWidth,
    double DockHeight,
    double CornerRadius);

/// <summary>
/// Dock çubuğunun geometrisini ve ekran altı hizalamasını üretir.
/// </summary>
internal static class DockGeometry
{
    public const double WindowHeight = 140.0;
    // DockBar pencere yerleşimi için bu sabitleri kullanır.
    public const double DockHeight = 56.0;
    public const double BottomMargin = 8.0;
    public const double IslandGap = 10;

    public static DockMetrics Metrics(DockStyle style) => style switch
    {
        DockStyle.Notch => new(58, 0, 24, 14, 160),
        DockStyle.Islands => new(DockHeight, BottomMargin, 28, 10, 100),
        _ => new(DockHeight, BottomMargin, 18, 10, 56),
    };
    public const double MinDockWidth = 360.0;
    public const double ScreenHorizontalMargin = 80.0;

    public static double MaxDockWidthFor(double canvasWidth)
    {
        double available = Math.Max(MinDockWidth, canvasWidth - ScreenHorizontalMargin);
        return Math.Min(available, Math.Max(2.0, canvasWidth));
    }

    public static DockGeometryLayout ComputeLayout(double canvasWidth, double canvasHeight, double dockWidth, DockMetrics metrics)
    {
        double safeCanvasW = Math.Max(2.0, canvasWidth);
        double safeCanvasH = Math.Max(2.0, canvasHeight);

        double maxW = MaxDockWidthFor(safeCanvasW);
        double minW = Math.Min(MinDockWidth, maxW);
        double w = Math.Clamp(dockWidth, minW, maxW);
        double h = Math.Min(metrics.Height, safeCanvasH);
        double x = (safeCanvasW - w) / 2.0;
        double y = Math.Max(0.0, safeCanvasH - metrics.Bottom - h);
        double r = Math.Min(metrics.Radius, Math.Min(w, h) / 2.0);

        return new DockGeometryLayout(x, y, w, h, r);
    }

    public static PathGeometry Notch(DockGeometryLayout shape, bool outline)
    {
        var geo = NotchGeometry.Build(shape.DockX + shape.DockWidth / 2, shape.DockWidth,
            shape.DockHeight, shape.CornerRadius, 14, outline).Clone();
        geo.Transform = new MatrixTransform(1, 0, 0, -1, 0, shape.DockY + shape.DockHeight);
        geo.Freeze();
        return geo;
    }

    /// <param name="left">Sol kapsülün genişliği; sıfır ya da eksiyse kapsül yok. Sağ da öyle.</param>
    public static PathGeometry Islands(DockGeometryLayout shape, double left, double right, double reveal)
    {
        // Her kapsül kendi çizgisinden büyür. Dar ekranlarda aradaki boşlukları koru.
        double gap = 8 + (IslandGap - 8) * reveal;
        double leftGap = left > 0 ? gap : 0, rightGap = right > 0 ? gap : 0;
        double available = Math.Max(0, shape.DockWidth - leftGap - rightGap);
        left = left > 0 ? 14 + (left - 14) * reveal : 0;
        right = right > 0 ? 14 + (right - 14) * reveal : 0;
        double scale = Math.Min(1, available / (left + right + 2));
        left *= scale;
        right *= scale;
        var geo = new PathGeometry();
        if (left > 0) Add(shape.DockX, left);
        Add(shape.DockX + left + leftGap, available - left - right);
        if (right > 0) Add(shape.DockX + shape.DockWidth - right, right);
        geo.Freeze();
        return geo;

        void Add(double x, double width) =>
            geo.Figures.Add(RoundedFigure(shape with { DockX = x, DockWidth = width }));
    }

    public static PathGeometry BuildGeometry(DockGeometryLayout layout)
    {
        var geo = new PathGeometry(new[] { RoundedFigure(layout) });
        geo.Freeze();
        return geo;
    }

    static PathFigure RoundedFigure(in DockGeometryLayout layout)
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

        return new PathFigure(new Point(x + r, y), segs, closed: true) { IsFilled = true };
    }
}
