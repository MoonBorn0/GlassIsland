using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace GlassIsland.App;

/// <summary>
/// Yapay zeka kaynakları için sade vektör simgeleri (dondurulmuş Geometry) ve renkleri.
/// </summary>
internal static class SourceIcons
{
    public static readonly SolidColorBrush ClaudeBrush = Frozen(Color.FromRgb(0xE8, 0x82, 0x5A));
    public static readonly SolidColorBrush CodexBrush = Frozen(Color.FromRgb(0x8F, 0xB8, 0xFF));
    public static readonly SolidColorBrush OtherBrush = Frozen(Color.FromRgb(0xB4, 0x8C, 0xFF));
    public static readonly SolidColorBrush DockStartLightBrush = Frozen(Color.FromRgb(0x82, 0x52, 0xEE));

    /// <summary>Claude: hafif içbükey kenarlı dört köşeli parıltı yıldızı (dolu).</summary>
    public static Geometry ClaudeGeometry { get; } = BuildClaudeGeometry();

    /// <summary>Codex: uçbirim istemi ">_" (çizgi).</summary>
    public static Geometry CodexGeometry { get; } = BuildCodexGeometry();

    /// <summary>Gemini: çerçeveli eşkenar dörtgen (çizgi).</summary>
    public static Geometry GeminiGeometry { get; } = BuildGeminiGeometry();

    /// <summary>Dock başlat düğmesi: 2x2 yuvarlatılmış kare ızgarası (dolu).</summary>
    public static Geometry DockStartGeometry { get; } = BuildDockStartGeometry();

    public static SolidColorBrush BrushFor(string source)
    {
        var name = source.Trim();
        if (string.Equals(name, "Claude", StringComparison.OrdinalIgnoreCase)) return ClaudeBrush;
        if (string.Equals(name, "Codex", StringComparison.OrdinalIgnoreCase)) return CodexBrush;
        return OtherBrush;
    }

    public static bool TryGetGeometry(string source, out Geometry? geometry, out bool isFilled)
    {
        var name = source.Trim();
        if (string.Equals(name, "Claude", StringComparison.OrdinalIgnoreCase))
        {
            geometry = ClaudeGeometry;
            isFilled = true;
            return true;
        }
        if (string.Equals(name, "Codex", StringComparison.OrdinalIgnoreCase))
        {
            geometry = CodexGeometry;
            isFilled = false;
            return true;
        }
        if (string.Equals(name, "Gemini", StringComparison.OrdinalIgnoreCase))
        {
            geometry = GeminiGeometry;
            isFilled = false;
            return true;
        }
        geometry = null;
        isFilled = false;
        return false;
    }

    public static string FallbackInitial(string source)
    {
        var trimmed = source.Trim();
        return trimmed.Length > 0 ? char.ToUpperInvariant(trimmed[0]).ToString() : "?";
    }

    /// <summary>Verilen kaynak için vektör Path'ini ya da bilinmeyen kaynaklarda ilk harf TextBlock'unu yapılandırır.</summary>
    public static void ApplyTo(string source, Path iconPath, TextBlock fallbackText, Brush brush, double size)
    {
        if (TryGetGeometry(source, out var geo, out bool isFilled) && geo != null)
        {
            iconPath.Data = geo;
            iconPath.Width = size;
            iconPath.Height = size;
            iconPath.Stretch = Stretch.Uniform;
            if (isFilled)
            {
                iconPath.Fill = brush;
                iconPath.Stroke = null;
                iconPath.StrokeThickness = 0;
            }
            else
            {
                iconPath.Fill = null;
                iconPath.Stroke = brush;
                iconPath.StrokeThickness = Math.Max(1.3, Math.Round(size * 0.135, 1));
                iconPath.StrokeStartLineCap = PenLineCap.Round;
                iconPath.StrokeEndLineCap = PenLineCap.Round;
                iconPath.StrokeLineJoin = PenLineJoin.Round;
            }
            iconPath.Visibility = Visibility.Visible;
            fallbackText.Visibility = Visibility.Collapsed;
        }
        else
        {
            iconPath.Visibility = Visibility.Collapsed;
            iconPath.Data = null;
            fallbackText.Text = FallbackInitial(source);
            fallbackText.Foreground = brush;
            fallbackText.FontSize = Math.Max(9, Math.Round(size * 0.85));
            fallbackText.Visibility = Visibility.Visible;
        }
    }

    static Geometry BuildClaudeGeometry()
    {
        var fig = new PathFigure(new Point(8, 1), new PathSegment[]
        {
            new QuadraticBezierSegment(new Point(8.5, 7.5), new Point(15, 8), isStroked: true),
            new QuadraticBezierSegment(new Point(8.5, 8.5), new Point(8, 15), isStroked: true),
            new QuadraticBezierSegment(new Point(7.5, 8.5), new Point(1, 8), isStroked: true),
            new QuadraticBezierSegment(new Point(7.5, 7.5), new Point(8, 1), isStroked: true),
        }, closed: true) { IsFilled = true };
        var geo = new PathGeometry(new[] { fig });
        geo.Freeze();
        return geo;
    }

    static Geometry BuildCodexGeometry()
    {
        var chevron = new PathFigure(new Point(2.5, 4.5), new PathSegment[]
        {
            new LineSegment(new Point(7.5, 8.0), isStroked: true),
            new LineSegment(new Point(2.5, 11.5), isStroked: true),
        }, closed: false) { IsFilled = false };

        var underscore = new PathFigure(new Point(8.8, 11.5), new PathSegment[]
        {
            new LineSegment(new Point(13.8, 11.5), isStroked: true),
        }, closed: false) { IsFilled = false };

        var geo = new PathGeometry(new[] { chevron, underscore });
        geo.Freeze();
        return geo;
    }

    static Geometry BuildGeminiGeometry()
    {
        var diamond = new PathFigure(new Point(8, 2), new PathSegment[]
        {
            new LineSegment(new Point(14, 8), isStroked: true),
            new LineSegment(new Point(8, 14), isStroked: true),
            new LineSegment(new Point(2, 8), isStroked: true),
        }, closed: true) { IsFilled = false };

        var geo = new PathGeometry(new[] { diamond });
        geo.Freeze();
        return geo;
    }

    /// <summary>Başlat: dört mavi kare, aralarında ince boşluk (Windows 11 başlat düğmesi gibi).</summary>
    static Geometry BuildDockStartGeometry()
    {
        const double size = 7.4, gap = 1.2, radius = 0.6;
        var group = new GeometryGroup();
        group.Children.Add(new RectangleGeometry(new Rect(0, 0, size, size), radius, radius));
        group.Children.Add(new RectangleGeometry(new Rect(size + gap, 0, size, size), radius, radius));
        group.Children.Add(new RectangleGeometry(new Rect(0, size + gap, size, size), radius, radius));
        group.Children.Add(new RectangleGeometry(new Rect(size + gap, size + gap, size, size), radius, radius));
        group.Freeze();
        return group;
    }

    /// <summary>Başlat düğmesi dolgusu: açık maviden koyu maviye çapraz geçiş.</summary>
    public static Brush DockStartBrush { get; } = BuildDockStartBrush();

    static Brush BuildDockStartBrush()
    {
        var b = new LinearGradientBrush(Color.FromRgb(0x4C, 0xC2, 0xFF), Color.FromRgb(0x00, 0x67, 0xC0), new Point(0, 0), new Point(1, 1));
        b.Freeze();
        return b;
    }

    static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
