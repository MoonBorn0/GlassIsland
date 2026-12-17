using System;
using System.Windows;
using System.Windows.Media;

namespace GlassIsland.App;

/// <summary>Ana hap, sağ baloncuk, alt detay kartı ve metaball köprülerinin tek karelik yerleşim hesabı.</summary>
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
    double BubbleWidth,
    double CenterDistance,
    bool HasBridge,
    bool HasCard,
    double CardX,
    double CardY,
    double CardWidth,
    double CardHeight,
    double CardRadius,
    double CardGap,
    double NeckX,
    bool HasCardNeck)
{
    public double BubbleX => BubbleCenter.X - BubbleRadius;
    public double BubbleY => BubbleCenter.Y - BubbleRadius;
    public double BubbleHeight => BubbleRadius * 2.0;
    public double BubbleStraight => Math.Max(0.0, BubbleWidth - BubbleHeight);
}

/// <summary>
/// Ana hap ile sağdaki baloncuğu ya da alttaki detay kartını tek bir akışkan (metaball) şekil olarak çizer.
/// - Sağ baloncuk: Hiroyuki Sato'nun iki çemberli metaball yöntemi; aralık 8 px'e ulaşmadan incelip kopar.
/// - Alt detay kartı: ada alt kenarı ile kart üst kenarı arasında içbükey kübik Bézier'lerle sürekli ince bir
///   akışkan boyun kurulur; böylece fare kart geçişinde pencere bölgesinden çıkmaz ve tek kesintisiz kenar ışığı oluşur.
/// </summary>
internal static class Metaball
{
    const double BaseSpread = 0.5;
    const double HandleSize = 2.4;
    /// <summary>İki çember yüzeyi arasındaki boşluk bu değere gelmeden köprü incelip kopar (&lt; 8 px).</summary>
    const double SnapGap = 6.8;
    const double CardEdgeMargin = 10.0;
    const double CardNeckAttachHalf = 26.0;
    const double CardNeckWaistHalf = 11.0;

    public static IslandGeometryLayout ComputeLayout(
        double canvasWidth,
        double top,
        double pillW,
        double pillH,
        double maxRadius,
        double bubbleDiameter,
        double bubbleTargetSize,
        double bubbleGap,
        double cardHeight = 0,
        double cardTargetHeight = 0,
        double cardTargetWidth = 0,
        double cardRadius = 16,
        double cardGap = 8,
        double cardCenterX = 0,
        double bubbleWidth = 0)
    {
        double r = Math.Min(Math.Min(pillH / 2.0, maxRadius), pillW / 2.0);
        double r1 = r;
        double t = bubbleTargetSize > 0 ? Math.Clamp(bubbleDiameter / bubbleTargetSize, 0.0, 1.0) : 0.0;
        double r2 = bubbleDiameter / 2.0;
        double effBubbleW = Math.Max(bubbleDiameter, bubbleWidth);
        double straight = Math.Max(0.0, effBubbleW - bubbleDiameter);

        // Baloncuğun sol uç çemberi (c2) hapın sağ uç çemberinden başlar, tam açıldığında gap=8 konumuna ulaşır.
        double finalDist = r1 + bubbleGap + bubbleTargetSize / 2.0;
        double d = finalDist * t;
        double extraRight = r2 > 0.01 ? Math.Max(0.0, d + straight + r2 - r1) : 0.0;

        double totalW = pillW + extraRight;
        double pillX = (canvasWidth - totalW) / 2.0;
        double cy = top + pillH / 2.0;
        var c1 = new Point(pillX + pillW - r1, cy);
        var c2 = new Point(c1.X + d, cy);

        bool hasBubble = r2 >= 0.5 && (d + straight + r2 > r1 + 0.05);
        double surfaceGap = d - (r1 + r2);
        bool hasBridge = hasBubble && d > Math.Abs(r1 - r2) + 0.05 && surfaceGap < SnapGap;

        bool hasCard = cardHeight >= 1.0 && cardTargetHeight > 0 && cardTargetWidth > 0;
        double cX = 0, cY = 0, cW = 0, cH = 0, cR = 0, neckX = 0;
        bool hasCardNeck = false;

        if (hasCard)
        {
            double ct = Math.Clamp(cardHeight / cardTargetHeight, 0.0, 1.0);
            cW = cardTargetWidth * (0.68 + 0.32 * ct);
            cH = cardHeight;
            cR = Math.Clamp(cardRadius, 0, Math.Min(cW, cH) / 2.0);

            double minX = CardEdgeMargin;
            double maxX = Math.Max(minX, canvasWidth - CardEdgeMargin - cW);
            double anchorX = cardCenterX > 0 ? cardCenterX : canvasWidth / 2.0;
            cX = Math.Clamp(anchorX - cW / 2.0, minX, maxX);
            cY = top + pillH + cardGap * ct;

            double overlapL = Math.Max(pillX + r, cX + cR);
            double overlapR = Math.Min(pillX + pillW - r, cX + cW - cR);
            hasCardNeck = !hasBubble && pillH >= 20.0 && (overlapR - overlapL) >= 16.0;
            if (hasCardNeck)
            {
                double maxAttach = Math.Max(4.0, (overlapR - overlapL) / 2.0 - 1.0);
                double attachHalf = Math.Min(CardNeckAttachHalf, maxAttach);
                neckX = Math.Clamp(anchorX, overlapL + attachHalf, overlapR - attachHalf);
            }
            else
            {
                neckX = cX + cW / 2.0;
            }
        }

        return new IslandGeometryLayout(
            pillX, top, pillW, pillH, r,
            hasBubble, c1, r1, c2, r2, effBubbleW, d, hasBridge,
            hasCard, cX, cY, cW, cH, cR, cardGap, neckX, hasCardNeck);
    }

    public static PathGeometry BuildGeometry(in IslandGeometryLayout layout)
    {
        if (!layout.HasBubble)
        {
            if (!layout.HasCard)
            {
                var onlyPill = new PathGeometry(new[] { BuildPillFigure(layout.PillX, layout.PillY, layout.PillWidth, layout.PillHeight, layout.CornerRadius) });
                onlyPill.Freeze();
                return onlyPill;
            }

            if (layout.HasCardNeck)
            {
                var mergedCard = new PathGeometry(new[] { BuildPillWithCardFigure(layout) });
                mergedCard.Freeze();
                return mergedCard;
            }

            var separateCard = new PathGeometry(new[]
            {
                BuildPillFigure(layout.PillX, layout.PillY, layout.PillWidth, layout.PillHeight, layout.CornerRadius),
                BuildPillFigure(layout.CardX, layout.CardY, layout.CardWidth, layout.CardHeight, layout.CardRadius),
            });
            separateCard.Freeze();
            return separateCard;
        }

        bool isCapsule = layout.BubbleStraight > 0.01;
        if (!layout.HasBridge || !TryComputeBridge(layout.CapCenter, layout.CapRadius, layout.BubbleCenter, layout.BubbleRadius, layout.CenterDistance, out var bridge))
        {
            // Kapsül açılırken/kapanırken sol uç çemberi henüz hapın içindeyse (köprü oluşamıyorken)
            // iki şekli birleştirip iç kenar dikişini önle.
            if (layout.BubbleX < layout.PillX + layout.PillWidth - 0.05)
                return BuildUnionFallback(layout);

            var bubbleFig = isCapsule
                ? BuildPillFigure(layout.BubbleX, layout.BubbleY, layout.BubbleWidth, layout.BubbleHeight, layout.BubbleRadius)
                : BuildCircleFigure(layout.BubbleCenter, layout.BubbleRadius);
            var figs = layout.HasCard
                ? new[]
                {
                    BuildPillFigure(layout.PillX, layout.PillY, layout.PillWidth, layout.PillHeight, layout.CornerRadius),
                    bubbleFig,
                    BuildPillFigure(layout.CardX, layout.CardY, layout.CardWidth, layout.CardHeight, layout.CardRadius),
                }
                : new[]
                {
                    BuildPillFigure(layout.PillX, layout.PillY, layout.PillWidth, layout.PillHeight, layout.CornerRadius),
                    bubbleFig,
                };
            var separate = new PathGeometry(figs);
            separate.Freeze();
            return separate;
        }

        // Köprü etkin: hapın sağ ucu tam yarım daire, r2 <= r1 ve kapsül ise boyun sol yarım çembere bağlanıyorken
        // tek temiz dış kontur çizilir (iç dikiş yok).
        bool canUseUnifiedOutline = Math.Abs(layout.CornerRadius - layout.PillHeight / 2.0) < 0.1
                                 && layout.BubbleRadius <= layout.CapRadius + 0.1
                                 && (!isCapsule || bridge.Angle3 >= Math.PI / 2.0);

        if (canUseUnifiedOutline)
        {
            var figs = layout.HasCard
                ? new[] { BuildMergedFigure(layout, bridge), BuildPillFigure(layout.CardX, layout.CardY, layout.CardWidth, layout.CardHeight, layout.CardRadius) }
                : new[] { BuildMergedFigure(layout, bridge) };
            var merged = new PathGeometry(figs);
            merged.Freeze();
            return merged;
        }

        // Nadir geçiş (ör. baloncuk kapanırken hap 44 px'ten büyürse): genel birleşimle güvenli yol.
        return BuildCombinedFallback(layout, bridge);
    }

    /// <summary>
    /// Üstteki ada hapı, ortadaki içbükey dikey metaball boynu ve alttaki yuvarlak kartı tek saat yönlü
    /// dış kontur olarak çizer (iç dikiş yok, kenar ışığı ve pencere bölgesi tek parça olur).
    /// </summary>
    static PathFigure BuildPillWithCardFigure(in IslandGeometryLayout l)
    {
        double pL = l.PillX;
        double pT = l.PillY;
        double pR = l.PillX + l.PillWidth;
        double pB = l.PillY + l.PillHeight;
        double rP = l.CornerRadius;

        double cL = l.CardX;
        double cT = l.CardY;
        double cR = l.CardX + l.CardWidth;
        double cB = l.CardY + l.CardHeight;
        double rC = l.CardRadius;

        double overlapL = Math.Max(pL + rP, cL + rC);
        double overlapR = Math.Min(pR - rP, cR - rC);
        double maxAttach = Math.Max(4.0, (overlapR - overlapL) / 2.0 - 1.0);
        double attachHalf = Math.Min(CardNeckAttachHalf, maxAttach);
        double neckX = Math.Clamp(l.NeckX, overlapL + attachHalf, overlapR - attachHalf);

        double gap = Math.Max(0.0, cT - pB);
        double pinch = l.CardGap > 0.01 ? Math.Clamp(gap / l.CardGap, 0.0, 1.0) : 0.0;
        double targetWaist = Math.Min(attachHalf, CardNeckWaistHalf);
        double waistHalf = attachHalf - (attachHalf - targetWaist) * Math.Pow(pinch, 0.75);

        double neckLeft = neckX - attachHalf;
        double neckRight = neckX + attachHalf;
        double yMid = (pB + cT) / 2.0;

        var pSz = new Size(rP, rP);
        var cSz = new Size(rC, rC);
        var segs = new PathSegmentCollection(22);

        // 1. Ada üst kenar -> sağ üst köşe -> sağ kenar -> sağ alt köşe
        segs.Add(new LineSegment(new Point(pR - rP, pT), isStroked: true));
        segs.Add(new ArcSegment(new Point(pR, pT + rP), pSz, 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true));
        if (l.PillHeight > 2 * rP + 0.01)
            segs.Add(new LineSegment(new Point(pR, pB - rP), isStroked: true));
        segs.Add(new ArcSegment(new Point(pR - rP, pB), pSz, 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true));

        // 2. Ada alt kenarı -> sağ boyun başlangıcı
        if (pR - rP > neckRight + 0.01)
            segs.Add(new LineSegment(new Point(neckRight, pB), isStroked: true));

        // 3. Sağ dikey metaball boynu (ada alt kenarı -> sağ bel -> kart üst kenarı)
        if (gap >= 0.25)
        {
            double dx = attachHalf - waistHalf;
            double halfGap = gap / 2.0;
            const double kx = 0.65;
            const double ky = 0.35;

            segs.Add(new BezierSegment(
                new Point(neckRight - kx * dx, pB),
                new Point(neckX + waistHalf, pB + ky * halfGap),
                new Point(neckX + waistHalf, yMid),
                isStroked: true));
            segs.Add(new BezierSegment(
                new Point(neckX + waistHalf, cT - ky * halfGap),
                new Point(neckRight - kx * dx, cT),
                new Point(neckRight, cT),
                isStroked: true));
        }
        else
        {
            segs.Add(new LineSegment(new Point(neckRight, cT), isStroked: true));
        }

        // 4. Kart çevresi (saat yönünde)
        if (cR - rC > neckRight + 0.01)
            segs.Add(new LineSegment(new Point(cR - rC, cT), isStroked: true));
        segs.Add(new ArcSegment(new Point(cR, cT + rC), cSz, 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true));
        if (l.CardHeight > 2 * rC + 0.01)
            segs.Add(new LineSegment(new Point(cR, cB - rC), isStroked: true));
        segs.Add(new ArcSegment(new Point(cR - rC, cB), cSz, 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true));
        if (cR - rC > cL + rC + 0.01)
            segs.Add(new LineSegment(new Point(cL + rC, cB), isStroked: true));
        segs.Add(new ArcSegment(new Point(cL, cB - rC), cSz, 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true));
        if (l.CardHeight > 2 * rC + 0.01)
            segs.Add(new LineSegment(new Point(cL, cT + rC), isStroked: true));
        segs.Add(new ArcSegment(new Point(cL + rC, cT), cSz, 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true));
        if (neckLeft > cL + rC + 0.01)
            segs.Add(new LineSegment(new Point(neckLeft, cT), isStroked: true));

        // 5. Sol dikey metaball boynu (kart üst kenarı -> sol bel -> ada alt kenarı)
        if (gap >= 0.25)
        {
            double dx = attachHalf - waistHalf;
            double halfGap = gap / 2.0;
            const double kx = 0.65;
            const double ky = 0.35;

            segs.Add(new BezierSegment(
                new Point(neckLeft + kx * dx, cT),
                new Point(neckX - waistHalf, cT - ky * halfGap),
                new Point(neckX - waistHalf, yMid),
                isStroked: true));
            segs.Add(new BezierSegment(
                new Point(neckX - waistHalf, pB + ky * halfGap),
                new Point(neckLeft + kx * dx, pB),
                new Point(neckLeft, pB),
                isStroked: true));
        }
        else
        {
            segs.Add(new LineSegment(new Point(neckLeft, pB), isStroked: true));
        }

        // 6. Ada alt kenarı -> sol alt köşe -> sol kenar -> sol üst köşe
        if (neckLeft > pL + rP + 0.01)
            segs.Add(new LineSegment(new Point(pL + rP, pB), isStroked: true));
        segs.Add(new ArcSegment(new Point(pL, pB - rP), pSz, 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true));
        if (l.PillHeight > 2 * rP + 0.01)
            segs.Add(new LineSegment(new Point(pL, pT + rP), isStroked: true));
        segs.Add(new ArcSegment(new Point(pL + rP, pT), pSz, 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true));

        return new PathFigure(new Point(pL + rP, pT), segs, closed: true);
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

        var segments = new PathSegmentCollection(15);

        // Üst düz kenar
        if (rightArcStartX > leftArcEndX + 0.01)
            segments.Add(new LineSegment(new Point(rightArcStartX, top), isStroked: true));

        // Sağ uç üst kavis: (c1.X, top) -> p2
        if (b.Angle1 < Math.PI / 2.0 - 1e-3)
            segments.Add(new ArcSegment(b.P2, new Size(r, r), 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true));

        // Üst metaball boynu: p2 -> p4
        segments.Add(new BezierSegment(b.Cp2, b.Cp4, b.P4, isStroked: true));

        // Baloncuğun dış konturu: daire ise p4 -> p3; kapsül ise sol üst yay -> üst düz -> sağ yarım daire -> alt düz -> sol alt yay
        double r2 = l.BubbleRadius;
        double straight = l.BubbleStraight;
        if (straight > 0.01)
        {
            double bTop = cy - r2;
            double bBottom = cy + r2;
            double leftCapX = l.BubbleCenter.X;
            double rightCapX = leftCapX + straight;
            var r2Sz = new Size(r2, r2);

            if (b.Angle3 > Math.PI / 2.0 + 1e-3)
                segments.Add(new ArcSegment(new Point(leftCapX, bTop), r2Sz, 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true));
            segments.Add(new LineSegment(new Point(rightCapX, bTop), isStroked: true));
            segments.Add(new ArcSegment(new Point(rightCapX + r2, cy), r2Sz, 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true));
            segments.Add(new ArcSegment(new Point(rightCapX, bBottom), r2Sz, 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true));
            segments.Add(new LineSegment(new Point(leftCapX, bBottom), isStroked: true));
            if (b.Angle3 > Math.PI / 2.0 + 1e-3)
                segments.Add(new ArcSegment(b.P3, r2Sz, 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true));
        }
        else
        {
            bool bubbleLargeArc = b.Angle3 > Math.PI / 2.0;
            segments.Add(new ArcSegment(b.P3, new Size(r2, r2), 0, bubbleLargeArc, SweepDirection.Clockwise, isStroked: true));
        }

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

    static Geometry BuildBubbleGeometry(in IslandGeometryLayout l) =>
        l.BubbleStraight > 0.01
            ? new RectangleGeometry(new Rect(l.BubbleX, l.BubbleY, l.BubbleWidth, l.BubbleHeight), l.BubbleRadius, l.BubbleRadius)
            : new EllipseGeometry(l.BubbleCenter, l.BubbleRadius, l.BubbleRadius);

    static PathGeometry BuildUnionFallback(in IslandGeometryLayout l)
    {
        Geometry pill = new RectangleGeometry(new Rect(l.PillX, l.PillY, l.PillWidth, l.PillHeight), l.CornerRadius, l.CornerRadius);
        var result = Geometry.Combine(pill, BuildBubbleGeometry(l), GeometryCombineMode.Union, null);
        if (l.HasCard)
            result.Figures.Add(BuildPillFigure(l.CardX, l.CardY, l.CardWidth, l.CardHeight, l.CardRadius));
        result.Freeze();
        return result;
    }

    static PathGeometry BuildCombinedFallback(in IslandGeometryLayout l, in BridgePoints b)
    {
        Geometry combined = new RectangleGeometry(new Rect(l.PillX, l.PillY, l.PillWidth, l.PillHeight), l.CornerRadius, l.CornerRadius);
        var bubble = BuildBubbleGeometry(l);

        var bridgeFig = new PathFigure(b.P2, new PathSegment[]
        {
            new BezierSegment(b.Cp2, b.Cp4, b.P4, isStroked: true),
            new LineSegment(b.P3, isStroked: true),
            new BezierSegment(b.Cp3, b.Cp1, b.P1, isStroked: true),
        }, closed: true);
        var bridgeGeo = new PathGeometry(new[] { bridgeFig });
        combined = Geometry.Combine(combined, bridgeGeo, GeometryCombineMode.Union, null);

        var result = Geometry.Combine(combined, bubble, GeometryCombineMode.Union, null);
        if (l.HasCard)
            result.Figures.Add(BuildPillFigure(l.CardX, l.CardY, l.CardWidth, l.CardHeight, l.CardRadius));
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
