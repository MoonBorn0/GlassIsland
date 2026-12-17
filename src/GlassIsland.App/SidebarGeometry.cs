using System;
using System.Windows;
using System.Windows.Media;

namespace GlassIsland.App;

/// <summary>Sağ kenar çubuğu, içbükey kenar bağlantıları ve sola akan kart/ayar panelinin tek karelik yerleşim hesabı.</summary>
internal readonly record struct SidebarGeometryLayout(
    double StripX,
    double StripY,
    double StripWidth,
    double StripHeight,
    double LeftRadius,
    double FilletRadius,
    bool HasPanel,
    double PanelX,
    double PanelY,
    double PanelWidth,
    double PanelHeight,
    double PanelRadius,
    double PanelGap,
    double NeckY,
    double NeckAttachHalf,
    bool HasNeck);

/// <summary>
/// Sağ ekran kenarına yapışık cam çubuğunu, üst/alt içbükey kenar kıvrımlarını (fillet) ve
/// sola doğru akan detay kartı / ayar paneli metaball boynunu tek kesintisiz kontur olarak üretir.
/// </summary>
internal static class SidebarGeometry
{
    public const double CollapsedWidth = 6.0;
    public const double CollapsedHeight = 56.0;
    public const double CollapsedHoverWidth = 14.0;
    public const double CollapsedHoverHeight = 120.0;

    public const double ExpandedWidth = 60.0;
    public const double MaxLeftRadius = 30.0;
    public const double MaxFilletRadius = 18.0;

    public const double HoverCardWidth = 216.0;
    public const double HoverCardHeight = 96.0;
    public const double HoverCardRadius = 16.0;

    public const double SettingsPanelWidth = 300.0;
    public const double SettingsPanelHeight = 300.0;
    public const double SettingsPanelRadius = 18.0;

    public const double PanelGap = 10.0;

    const double PanelLeftMargin = 8.0;
    const double PanelVerticalMargin = 10.0;
    const double NeckAttachHalf = 24.0;
    const double NeckWaistHalf = 11.0;

    public static SidebarGeometryLayout ComputeLayout(
        double canvasWidth,
        double canvasHeight,
        double stripWidth,
        double stripHeight,
        double panelOpen = 0.0,
        double panelTargetWidth = 0.0,
        double panelTargetHeight = 0.0,
        double panelRadius = HoverCardRadius,
        double panelAnchorY = 0.0)
    {
        double sW = Math.Max(1.0, stripWidth);
        double sH = Math.Clamp(stripHeight, 1.0, Math.Max(1.0, canvasHeight - 4.0));
        double sR = canvasWidth;
        double sL = sR - sW;
        double sT = (canvasHeight - sH) / 2.0;
        double sB = sT + sH;

        double rS = Math.Clamp(sW * 0.5, 0.0, Math.Min(MaxLeftRadius, sH * 0.5));
        double expandT = Math.Clamp((sW - CollapsedWidth) / (ExpandedWidth - CollapsedWidth), 0.0, 1.0);
        double maxFilletH = Math.Max(0.0, sW - rS - 1.0);
        double maxFilletV = Math.Max(0.0, Math.Min(sT, canvasHeight - sB) - 1.0);
        double fillet = Math.Min(MaxFilletRadius * expandT, Math.Min(maxFilletH, maxFilletV));

        bool hasPanel = panelOpen >= 0.02 && panelTargetWidth > 1.0 && panelTargetHeight > 1.0 && sW >= 18.0;
        double pX = 0, pY = 0, pW = 0, pH = 0, rP = 0, neckY = 0, attachHalf = 0;
        bool hasNeck = false;

        if (hasPanel)
        {
            double openT = Math.Clamp(panelOpen, 0.0, 1.0);
            double gap = PanelGap * openT;
            double pR = sL - gap;
            double maxPanelW = Math.Max(2.0, pR - PanelLeftMargin);
            pW = Math.Min(maxPanelW, Math.Max(2.0, panelTargetWidth * openT));
            pH = Math.Min(canvasHeight - 2.0 * PanelVerticalMargin, Math.Max(16.0, panelTargetHeight * (0.72 + 0.28 * openT)));
            pX = pR - pW;

            double anchor = panelAnchorY > 0 ? panelAnchorY : canvasHeight / 2.0;
            double minY = PanelVerticalMargin;
            double maxY = Math.Max(minY, canvasHeight - PanelVerticalMargin - pH);
            pY = Math.Clamp(anchor - pH / 2.0, minY, maxY);
            double pB = pY + pH;
            rP = Math.Clamp(panelRadius, 0.0, Math.Min(pW, pH) / 2.0);

            double overlapT = Math.Max(sT + rS, pY + rP);
            double overlapB = Math.Min(sB - rS, pB - rP);
            hasNeck = pW >= 8.0 && (overlapB - overlapT) >= 16.0;
            if (hasNeck)
            {
                double maxAttach = Math.Max(4.0, (overlapB - overlapT) / 2.0 - 0.5);
                attachHalf = Math.Min(NeckAttachHalf, maxAttach);
                neckY = Math.Clamp(anchor, overlapT + attachHalf, overlapB - attachHalf);
            }
            else
            {
                neckY = pY + pH / 2.0;
            }
        }

        return new SidebarGeometryLayout(
            sL, sT, sW, sH, rS, fillet,
            hasPanel, pX, pY, pW, pH, rP, PanelGap, neckY, attachHalf, hasNeck);
    }

    public static PathGeometry BuildGeometry(in SidebarGeometryLayout layout)
    {
        if (!layout.HasPanel)
        {
            var onlyStrip = new PathGeometry(new[] { BuildStripFigure(layout, includePanel: false) });
            onlyStrip.Freeze();
            return onlyStrip;
        }

        if (layout.HasNeck)
        {
            var merged = new PathGeometry(new[] { BuildStripFigure(layout, includePanel: true) });
            merged.Freeze();
            return merged;
        }

        var separate = new PathGeometry(new[]
        {
            BuildStripFigure(layout, includePanel: false),
            BuildRoundedRectFigure(layout.PanelX, layout.PanelY, layout.PanelWidth, layout.PanelHeight, layout.PanelRadius),
        });
        separate.Freeze();
        return separate;
    }

    /// <summary>
    /// Saat yönünde tek kapalı dış kontur: sağ ekran kenarı çizgisiz (ekrandan akıyormuş gibi),
    /// alt/üst kenar bağlantıları içbükey yaylarla ve isteğe bağlı sola akan yatay metaball boynuyla.
    /// </summary>
    static PathFigure BuildStripFigure(in SidebarGeometryLayout l, bool includePanel)
    {
        double sL = l.StripX;
        double sR = l.StripX + l.StripWidth;
        double sT = l.StripY;
        double sB = l.StripY + l.StripHeight;
        double rS = l.LeftRadius;
        double f = l.FilletRadius;
        bool hasFillets = f >= 0.25;

        var startPoint = new Point(sR, hasFillets ? sT - f : sT);
        var sSz = new Size(rS, rS);
        var fSz = new Size(f, f);
        var segs = new PathSegmentCollection(includePanel ? 26 : 10);

        // 1. Sağ ekran kenarı (ekrana yapışık, kenar ışığı çizilmez)
        segs.Add(new LineSegment(new Point(sR, hasFillets ? sB + f : sB), isStroked: false));

        // 2. Alt içbükey kenar bağlantısı: (sR, sB + f) -> (sR - f, sB)
        if (hasFillets)
            segs.Add(new ArcSegment(new Point(sR - f, sB), fSz, 0, isLargeArc: false, SweepDirection.Counterclockwise, isStroked: true));

        // 3. Alt düz kenar -> sol alt köşe
        double rightEdgeEnd = hasFillets ? sR - f : sR;
        if (rightEdgeEnd > sL + rS + 0.01)
            segs.Add(new LineSegment(new Point(sL + rS, sB), isStroked: true));
        if (rS > 0.01)
            segs.Add(new ArcSegment(new Point(sL, sB - rS), sSz, 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true));

        // 4. Sol kenar (alttan üste) + varsa yatay metaball boynu ve sol panel
        if (!includePanel)
        {
            if (sB - rS > sT + rS + 0.01)
                segs.Add(new LineSegment(new Point(sL, sT + rS), isStroked: true));
        }
        else
        {
            AppendLeftNeckAndPanel(segs, l, sL, sT, sB, rS);
        }

        // 5. Sol üst köşe -> üst düz kenar
        if (rS > 0.01)
            segs.Add(new ArcSegment(new Point(sL + rS, sT), sSz, 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true));
        if (rightEdgeEnd > sL + rS + 0.01)
            segs.Add(new LineSegment(new Point(rightEdgeEnd, sT), isStroked: true));

        // 6. Üst içbükey kenar bağlantısı: (sR - f, sT) -> (sR, sT - f)
        if (hasFillets)
            segs.Add(new ArcSegment(startPoint, fSz, 0, isLargeArc: false, SweepDirection.Counterclockwise, isStroked: true));

        return new PathFigure(startPoint, segs, closed: true);
    }

    static void AppendLeftNeckAndPanel(PathSegmentCollection segs, in SidebarGeometryLayout l, double sL, double sT, double sB, double rS)
    {
        double pL = l.PanelX;
        double pT = l.PanelY;
        double pR = l.PanelX + l.PanelWidth;
        double pB = l.PanelY + l.PanelHeight;
        double rP = l.PanelRadius;
        var pSz = new Size(rP, rP);

        double attachHalf = l.NeckAttachHalf;
        double neckBottom = l.NeckY + attachHalf;
        double neckTop = l.NeckY - attachHalf;

        double gap = Math.Max(0.0, sL - pR);
        double pinch = l.PanelGap > 0.01 ? Math.Clamp(gap / l.PanelGap, 0.0, 1.0) : 0.0;
        double targetWaist = Math.Min(attachHalf, NeckWaistHalf);
        double waistHalf = attachHalf - (attachHalf - targetWaist) * Math.Pow(pinch, 0.75);
        double xMid = (pR + sL) / 2.0;

        // Çubuk alt-sol düz kenarı -> alt boyun başlangıcı
        if (sB - rS > neckBottom + 0.01)
            segs.Add(new LineSegment(new Point(sL, neckBottom), isStroked: true));

        // Alt yatay metaball boynu (çubuk sol kenarı -> alt bel -> panel sağ kenarı)
        if (gap >= 0.25)
        {
            double dy = attachHalf - waistHalf;
            double halfGap = gap / 2.0;
            const double ky = 0.65;
            const double kx = 0.35;

            segs.Add(new BezierSegment(
                new Point(sL, neckBottom - ky * dy),
                new Point(sL - kx * halfGap, l.NeckY + waistHalf),
                new Point(xMid, l.NeckY + waistHalf),
                isStroked: true));
            segs.Add(new BezierSegment(
                new Point(pR + kx * halfGap, l.NeckY + waistHalf),
                new Point(pR, neckBottom - ky * dy),
                new Point(pR, neckBottom),
                isStroked: true));
        }
        else
        {
            segs.Add(new LineSegment(new Point(pR, neckBottom), isStroked: true));
        }

        // Panel dış çevresi (saat yönünde)
        if (pB - rP > neckBottom + 0.01)
            segs.Add(new LineSegment(new Point(pR, pB - rP), isStroked: true));
        if (rP > 0.01)
            segs.Add(new ArcSegment(new Point(pR - rP, pB), pSz, 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true));
        if (pR - rP > pL + rP + 0.01)
            segs.Add(new LineSegment(new Point(pL + rP, pB), isStroked: true));
        if (rP > 0.01)
            segs.Add(new ArcSegment(new Point(pL, pB - rP), pSz, 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true));
        if (pB - rP > pT + rP + 0.01)
            segs.Add(new LineSegment(new Point(pL, pT + rP), isStroked: true));
        if (rP > 0.01)
            segs.Add(new ArcSegment(new Point(pL + rP, pT), pSz, 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true));
        if (pR - rP > pL + rP + 0.01)
            segs.Add(new LineSegment(new Point(pR - rP, pT), isStroked: true));
        if (rP > 0.01)
            segs.Add(new ArcSegment(new Point(pR, pT + rP), pSz, 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true));
        if (neckTop > pT + rP + 0.01)
            segs.Add(new LineSegment(new Point(pR, neckTop), isStroked: true));

        // Üst yatay metaball boynu (panel sağ kenarı -> üst bel -> çubuk sol kenarı)
        if (gap >= 0.25)
        {
            double dy = attachHalf - waistHalf;
            double halfGap = gap / 2.0;
            const double ky = 0.65;
            const double kx = 0.35;

            segs.Add(new BezierSegment(
                new Point(pR, neckTop + ky * dy),
                new Point(pR + kx * halfGap, l.NeckY - waistHalf),
                new Point(xMid, l.NeckY - waistHalf),
                isStroked: true));
            segs.Add(new BezierSegment(
                new Point(sL - kx * halfGap, l.NeckY - waistHalf),
                new Point(sL, neckTop + ky * dy),
                new Point(sL, neckTop),
                isStroked: true));
        }
        else
        {
            segs.Add(new LineSegment(new Point(sL, neckTop), isStroked: true));
        }

        // Çubuk üst-sol düz kenarı
        if (neckTop > sT + rS + 0.01)
            segs.Add(new LineSegment(new Point(sL, sT + rS), isStroked: true));
    }

    static PathFigure BuildRoundedRectFigure(double x, double y, double w, double h, double r)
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
}
