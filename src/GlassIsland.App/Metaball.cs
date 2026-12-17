using System;
using System.Windows;
using System.Windows.Media;

namespace GlassIsland.App;

/// <summary>Ana hap, baloncuk ve metaball köprüsünün tek karelik yerleşim hesabı.</summary>
internal readonly record struct IslandGeometryLayout(
    double PillX,
    double PillY,
    double PillWidth,
    double PillHeight,
    double CornerRadius,
    bool HasBubble,
    Point CapCenter,
    double CapRadius,
    Point BubbleCenter,
    double BubbleRadius,
    double CenterDistance,
    bool HasBridge);

/// <summary>
/// Ana hap ile sağdaki baloncuğu tek bir akışkan (metaball) şekil olarak çizer.
/// Köprü Hiroyuki Sato'nun iki çemberli metaball yöntemiyle kurulur; aralık son 8 px'e
/// ulaşmadan incelip kopar ve iki ayrı şekle döner.
/// </summary>
internal static class Metaball
{
    const double BaseSpread = 0.5;
    const double HandleSize = 2.4;
    /// <summary>İki çember yüzeyi arasındaki boşluk bu değere gelmeden köprü incelip kopar (&lt; 8 px).</summary>
    const double SnapGap = 6.8;

    public static IslandGeometryLayout ComputeLayout(
        double canvasWidth,
        double top,
        double pillW,
        double pillH,
        double maxRadius,
        double bubbleDiameter,
        double bubbleTargetSize,
        double bubbleGap)
    {
        double r = Math.Min(Math.Min(pillH / 2.0, maxRadius), pillW / 2.0);
        double r1 = r;
        double t = bubbleTargetSize > 0 ? Math.Clamp(bubbleDiameter / bubbleTargetSize, 0.0, 1.0) : 0.0;
        double r2 = bubbleDiameter / 2.0;

        // Baloncuk merkezi hapın sağ uç çemberinden başlar, tam açıldığında gap=8 konumuna ulaşır.
        double finalDist = r1 + bubbleGap + bubbleTargetSize / 2.0;
        double d = finalDist * t;
        double extraRight = r2 > 0.01 ? Math.Max(0.0, d + r2 - r1) : 0.0;

        double totalW = pillW + extraRight;
        double pillX = (canvasWidth - totalW) / 2.0;
        double cy = top + pillH / 2.0;
        var c1 = new Point(pillX + pillW - r1, cy);
        var c2 = new Point(c1.X + d, cy);

        bool hasBubble = r2 >= 0.5 && (d + r2 > r1 + 0.05);
        double surfaceGap = d - (r1 + r2);
        bool hasBridge = hasBubble && d > Math.Abs(r1 - r2) + 0.05 && surfaceGap < SnapGap;

        return new IslandGeometryLayout(
            pillX, top, pillW, pillH, r,
            hasBubble, c1, r1, c2, r2, d, hasBridge);
    }

    public static PathGeometry BuildGeometry(in IslandGeometryLayout layout)
    {
        if (!layout.HasBubble)
        {
            var onlyPill = new PathGeometry(new[] { BuildPillFigure(layout.PillX, layout.PillY, layout.PillWidth, layout.PillHeight, layout.CornerRadius) });
            onlyPill.Freeze();
            return onlyPill;
        }

        if (!layout.HasBridge || !TryComputeBridge(layout.CapCenter, layout.CapRadius, layout.BubbleCenter, layout.BubbleRadius, layout.CenterDistance, out var bridge))
        {
            var separate = new PathGeometry(new[]
            {
                BuildPillFigure(layout.PillX, layout.PillY, layout.PillWidth, layout.PillHeight, layout.CornerRadius),
                BuildCircleFigure(layout.BubbleCenter, layout.BubbleRadius),
            });
            separate.Freeze();
            return separate;
        }

        // Köprü etkin: hapın sağ ucu tam yarım daire ve r2 <= r1 iken tek temiz dış kontur çizilir (iç dikiş yok).
        bool canUseUnifiedOutline = Math.Abs(layout.CornerRadius - layout.PillHeight / 2.0) < 0.1
                                 && layout.BubbleRadius <= layout.CapRadius + 0.1;

        if (canUseUnifiedOutline)
        {
            var merged = new PathGeometry(new[] { BuildMergedFigure(layout, bridge) });
            merged.Freeze();
            return merged;
        }

        // Nadir geçiş (ör. baloncuk kapanırken hap 44 px'ten büyürse): genel birleşimle güvenli yol.
        return BuildCombinedFallback(layout, bridge);
    }

    static PathFigure BuildMergedFigure(in IslandGeometryLayout l, in BridgePoints b)
    {
        double left = l.PillX;
        double top = l.PillY;
        double bottom = l.PillY + l.PillHeight;
        double r = l.CornerRadius;
        double cy = l.CapCenter.Y;
        double rightArcStartX = l.CapCenter.X;
        double leftArcEndX = left + r;

        var segments = new PathSegmentCollection(10);

        // Üst düz kenar
        if (rightArcStartX > leftArcEndX + 0.01)
            segments.Add(new LineSegment(new Point(rightArcStartX, top), isStroked: true));

        // Sağ uç üst kavis: (c1.X, top) -> p2
        if (b.Angle1 < Math.PI / 2.0 - 1e-3)
            segments.Add(new ArcSegment(b.P2, new Size(r, r), 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true));

        // Üst metaball boynu: p2 -> p4
        segments.Add(new BezierSegment(b.Cp2, b.Cp4, b.P4, isStroked: true));

        // Baloncuğun sağ dış kavisi: p4 -> p3 (saat yönünde 2 * Angle3)
        bool bubbleLargeArc = b.Angle3 > Math.PI / 2.0;
        segments.Add(new ArcSegment(b.P3, new Size(l.BubbleRadius, l.BubbleRadius), 0, bubbleLargeArc, SweepDirection.Clockwise, isStroked: true));

        // Alt metaball boynu: p3 -> p1
        segments.Add(new BezierSegment(b.Cp3, b.Cp1, b.P1, isStroked: true));

        // Sağ uç alt kavis: p1 -> (c1.X, bottom)
        if (b.Angle1 < Math.PI / 2.0 - 1e-3)
            segments.Add(new ArcSegment(new Point(rightArcStartX, bottom), new Size(r, r), 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true));

        // Alt düz kenar
        if (rightArcStartX > leftArcEndX + 0.01)
            segments.Add(new LineSegment(new Point(leftArcEndX, bottom), isStroked: true));

        // Sol uç yarım daire (iki 90° yay olarak)
        segments.Add(new ArcSegment(new Point(left, cy), new Size(r, r), 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true));
        segments.Add(new ArcSegment(new Point(leftArcEndX, top), new Size(r, r), 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true));

        return new PathFigure(new Point(leftArcEndX, top), segments, closed: true);
    }

    static PathGeometry BuildCombinedFallback(in IslandGeometryLayout l, in BridgePoints b)
    {
        Geometry combined = new RectangleGeometry(new Rect(l.PillX, l.PillY, l.PillWidth, l.PillHeight), l.CornerRadius, l.CornerRadius);
        var bubble = new EllipseGeometry(l.BubbleCenter, l.BubbleRadius, l.BubbleRadius);

        var bridgeFig = new PathFigure(b.P2, new PathSegment[]
        {
            new BezierSegment(b.Cp2, b.Cp4, b.P4, isStroked: true),
            new LineSegment(b.P3, isStroked: true),
            new BezierSegment(b.Cp3, b.Cp1, b.P1, isStroked: true),
        }, closed: true);
        var bridgeGeo = new PathGeometry(new[] { bridgeFig });
        combined = Geometry.Combine(combined, bridgeGeo, GeometryCombineMode.Union, null);

        var result = Geometry.Combine(combined, bubble, GeometryCombineMode.Union, null);
        result.Freeze();
        return result;
    }

    readonly record struct BridgePoints(
        Point P1, Point P2, Point P3, Point P4,
        Point Cp1, Point Cp2, Point Cp3, Point Cp4,
        double Angle1, double Angle3);

    static bool TryComputeBridge(Point c1, double r1, Point c2, double r2, double d, out BridgePoints result)
    {
        result = default;
        if (r1 <= 0.5 || r2 <= 0.5 || d <= Math.Abs(r1 - r2) + 0.05) return false;

        double surfaceGap = d - (r1 + r2);
        if (surfaceGap >= SnapGap) return false;

        // Çemberler ayrıldıkça yayılım katsayısı v yumuşakça 0'a iner -> boyun incelip kopar.
        double fade = surfaceGap <= 0
            ? 1.0
            : Math.Pow(1.0 - surfaceGap / SnapGap, 1.25);
        double v = BaseSpread * fade;
        if (v < 0.015) return false;

        double u1 = 0, u2 = 0;
        if (d < r1 + r2)
        {
            u1 = Math.Acos(Math.Clamp((r1 * r1 + d * d - r2 * r2) / (2.0 * r1 * d), -1.0, 1.0));
            u2 = Math.Acos(Math.Clamp((r2 * r2 + d * d - r1 * r1) / (2.0 * r2 * d), -1.0, 1.0));
        }

        double maxSpread = Math.Acos(Math.Clamp((r1 - r2) / d, -1.0, 1.0));
        double angle1 = u1 + (maxSpread - u1) * v;
        double angle2 = -angle1;
        double angle3 = Math.PI - u2 - (Math.PI - u2 - maxSpread) * v;
        double angle4 = -angle3;

        if (angle1 <= 1e-4 || angle1 > Math.PI / 2.0 + 1e-4 || angle3 <= 1e-4 || angle3 >= Math.PI - 1e-4)
            return false;

        var p1 = Polar(c1, angle1, r1);
        var p2 = Polar(c1, angle2, r1);
        var p3 = Polar(c2, angle3, r2);
        var p4 = Polar(c2, angle4, r2);

        double totalRadius = r1 + r2;
        double dist13 = Dist(p1, p3);
        double d2 = Math.Min(v * HandleSize, dist13 / totalRadius);
        d2 *= Math.Min(1.0, (d * 2.0) / totalRadius);

        double h1 = r1 * d2;
        double h2 = r2 * d2;

        // Boyun çok inceldiğinde üst ve alt Bézier kollarının yatay ekseni aşıp kesişmesini önle.
        double cos1 = Math.Cos(angle1);
        if (cos1 > 1e-6)
            h1 = Math.Min(h1, (p1.Y - c1.Y) * 0.92 / cos1);

        double negCos3 = -Math.Cos(angle3);
        if (negCos3 > 1e-6)
            h2 = Math.Min(h2, (p3.Y - c2.Y) * 0.92 / negCos3);

        var cp1 = Polar(p1, angle1 - Math.PI / 2.0, h1);
        var cp2 = Polar(p2, angle2 + Math.PI / 2.0, h1);
        var cp3 = Polar(p3, angle3 + Math.PI / 2.0, h2);
        var cp4 = Polar(p4, angle4 - Math.PI / 2.0, h2);

        result = new BridgePoints(p1, p2, p3, p4, cp1, cp2, cp3, cp4, angle1, angle3);
        return true;
    }

    static PathFigure BuildPillFigure(double x, double y, double w, double h, double r)
    {
        r = Math.Clamp(r, 0, Math.Min(w, h) / 2.0);
        double right = x + w;
        double bottom = y + h;
        var sz = new Size(r, r);
        var segs = new PathSegmentCollection(8)
        {
            new LineSegment(new Point(right - r, y), isStroked: true),
            new ArcSegment(new Point(right, y + r), sz, 0, false, SweepDirection.Clockwise, isStroked: true),
        };
        if (h > 2 * r + 0.01)
            segs.Add(new LineSegment(new Point(right, bottom - r), isStroked: true));
        segs.Add(new ArcSegment(new Point(right - r, bottom), sz, 0, false, SweepDirection.Clockwise, isStroked: true));
        segs.Add(new LineSegment(new Point(x + r, bottom), isStroked: true));
        segs.Add(new ArcSegment(new Point(x, bottom - r), sz, 0, false, SweepDirection.Clockwise, isStroked: true));
        if (h > 2 * r + 0.01)
            segs.Add(new LineSegment(new Point(x, y + r), isStroked: true));
        segs.Add(new ArcSegment(new Point(x + r, y), sz, 0, false, SweepDirection.Clockwise, isStroked: true));
        return new PathFigure(new Point(x + r, y), segs, closed: true);
    }

    static PathFigure BuildCircleFigure(Point center, double r)
    {
        var sz = new Size(r, r);
        var top = new Point(center.X, center.Y - r);
        var bottom = new Point(center.X, center.Y + r);
        return new PathFigure(top, new PathSegment[]
        {
            new ArcSegment(bottom, sz, 0, false, SweepDirection.Clockwise, isStroked: true),
            new ArcSegment(top, sz, 0, false, SweepDirection.Clockwise, isStroked: true),
        }, closed: true);
    }

    static Point Polar(Point origin, double angle, double radius) =>
        new(origin.X + radius * Math.Cos(angle), origin.Y + radius * Math.Sin(angle));

    static double Dist(Point a, Point b)
    {
        double dx = b.X - a.X;
        double dy = b.Y - a.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}
