using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace GlassIsland.App;

/// <summary>Kullanım yüzdesini saat 12'den saat yönünde çizen yeniden kullanılabilir halka göstergesi.</summary>
public sealed class LimitRing : Grid
{
    static readonly SolidColorBrush ClaudeBrush = Frozen(Color.FromRgb(0xE8, 0x82, 0x5A));
    static readonly SolidColorBrush CodexBrush = Frozen(Color.FromRgb(0x8F, 0xB8, 0xFF));
    static readonly SolidColorBrush OtherBrush = Frozen(Color.FromRgb(0xB4, 0x8C, 0xFF));
    static readonly SolidColorBrush DangerBrush = Frozen(Color.FromRgb(0xFF, 0x7A, 0x7A));
    static readonly SolidColorBrush TrackDarkBrush = Frozen(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush TrackLightBrush = Frozen(Color.FromArgb(0x26, 0x14, 0x16, 0x1C));

    readonly Ellipse _track;
    readonly Path _arc;
    readonly TextBlock _initial;

    double _ringSize = 30;
    double _strokeThickness = 3;
    string? _lastKey;

    public double RingSize
    {
        get => _ringSize;
        set
        {
            _ringSize = value;
            ApplyDimensions();
        }
    }

    public double StrokeThickness
    {
        get => _strokeThickness;
        set
        {
            _strokeThickness = value;
            ApplyDimensions();
        }
    }

    public LimitRing()
    {
        Background = Brushes.Transparent;
        _track = new Ellipse
        {
            Stroke = TrackDarkBrush,
            StrokeThickness = _strokeThickness,
            IsHitTestVisible = false,
        };
        _arc = new Path
        {
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeThickness = _strokeThickness,
            Stretch = Stretch.None,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = false,
        };
        _initial = new TextBlock
        {
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };
        Children.Add(_track);
        Children.Add(_arc);
        Children.Add(_initial);
        ApplyDimensions();
    }

    public LimitRing(double size, double strokeThickness) : this()
    {
        _ringSize = size;
        _strokeThickness = strokeThickness;
        ApplyDimensions();
    }

    void ApplyDimensions()
    {
        Width = _ringSize;
        Height = _ringSize;
        _track.Width = _ringSize;
        _track.Height = _ringSize;
        _track.StrokeThickness = _strokeThickness;
        _arc.Width = _ringSize;
        _arc.Height = _ringSize;
        _arc.StrokeThickness = _strokeThickness;
        _initial.FontSize = Math.Max(9, Math.Round(_ringSize * 0.37));
        _lastKey = null;
    }

    /// <summary>Halkayı kaynak rengi, yüzde yayı ve isteğe bağlı baş harfle günceller.</summary>
    public void Update(string source, double usedPercent, bool lightGlass, bool showInitial)
    {
        double clamped = Math.Clamp(usedPercent, 0, 100);
        int tenths = (int)Math.Round(clamped * 10);
        bool danger = usedPercent >= 90.0;
        string key = $"{source}|{tenths}|{(danger ? 1 : 0)}|{(lightGlass ? 1 : 0)}|{(showInitial ? 1 : 0)}|{_ringSize:0.##}|{_strokeThickness:0.##}";
        if (key == _lastKey) return;
        _lastKey = key;

        _track.Stroke = lightGlass ? TrackLightBrush : TrackDarkBrush;
        _arc.Stroke = BrushFor(source, usedPercent);
        _arc.Data = BuildArcGeometry(_ringSize, _strokeThickness, clamped / 100.0);

        if (showInitial)
        {
            _initial.Text = SourceInitial(source);
            _initial.Visibility = Visibility.Visible;
        }
        else
        {
            _initial.Visibility = Visibility.Collapsed;
        }
    }

    public static Brush BrushFor(string source, double usedPercent)
    {
        if (usedPercent >= 90.0) return DangerBrush;
        if (string.Equals(source, "Claude", StringComparison.OrdinalIgnoreCase)) return ClaudeBrush;
        if (string.Equals(source, "Codex", StringComparison.OrdinalIgnoreCase)) return CodexBrush;
        return OtherBrush;
    }

    /// <summary>Halka ortasındaki tek harf: Claude = C, Codex = X, diğerleri ilk harf.</summary>
    public static string SourceInitial(string source)
    {
        if (string.Equals(source, "Codex", StringComparison.OrdinalIgnoreCase)) return "X";
        if (string.Equals(source, "Claude", StringComparison.OrdinalIgnoreCase)) return "C";
        var trimmed = source.Trim();
        return trimmed.Length > 0 ? char.ToUpperInvariant(trimmed[0]).ToString() : "?";
    }

    /// <summary>Saat 12'den başlayıp saat yönünde verilen oran kadar ilerleyen yay geometrisi üretir.</summary>
    public static Geometry? BuildArcGeometry(double size, double strokeThickness, double fraction)
    {
        double r = (size - strokeThickness) / 2.0;
        if (r <= 0.5 || fraction <= 0.001) return null;

        double cx = size / 2.0;
        double cy = size / 2.0;
        if (fraction >= 0.999)
        {
            var full = new EllipseGeometry(new Point(cx, cy), r, r);
            full.Freeze();
            return full;
        }

        double angle = fraction * 2.0 * Math.PI;
        var start = new Point(cx, cy - r);
        var end = new Point(cx + r * Math.Sin(angle), cy - r * Math.Cos(angle));
        bool isLargeArc = fraction > 0.5;

        var fig = new PathFigure(start, new PathSegment[]
        {
            new ArcSegment(end, new Size(r, r), 0, isLargeArc, SweepDirection.Clockwise, isStroked: true)
        }, closed: false);
        var geo = new PathGeometry(new[] { fig });
        geo.Freeze();
        return geo;
    }

    static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
