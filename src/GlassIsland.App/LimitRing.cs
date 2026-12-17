using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace GlassIsland.App;

/// <summary>Kullanım yüzdesini saat 12'den saat yönünde çizen yeniden kullanılabilir halka göstergesi.</summary>
public sealed class LimitRing : Grid
{
    static readonly SolidColorBrush DangerBrush = Frozen(Color.FromRgb(0xFF, 0x7A, 0x7A));
    static readonly SolidColorBrush TrackDarkBrush = Frozen(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush TrackLightBrush = Frozen(Color.FromArgb(0x26, 0x14, 0x16, 0x1C));

    readonly Ellipse _track;
    readonly Path _arc;
    readonly Path _icon;
    readonly TextBlock _initial;
    readonly TextBlock _value;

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
        _icon = new Path
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };
        _initial = new TextBlock
        {
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };
        _value = new TextBlock
        {
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };
        Children.Add(_track);
        Children.Add(_arc);
        Children.Add(_icon);
        Children.Add(_initial);
        Children.Add(_value);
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
        _lastKey = null;
    }

    /// <summary>Halkayı kaynak rengi, yüzde yayı (bilinmiyorsa boş iz) ve isteğe bağlı merkez simgesiyle günceller.</summary>
    public void Update(string source, double? usedPercent, bool lightGlass, bool showIcon)
    {
        int tenths;
        bool danger;
        double clamped = 0;
        if (usedPercent is double pct)
        {
            clamped = Math.Clamp(pct, 0, 100);
            tenths = (int)Math.Round(clamped * 10);
            danger = pct >= 90.0;
        }
        else
        {
            tenths = -1;
            danger = false;
        }

        string key = $"U|{source}|{tenths}|{(danger ? 1 : 0)}|{(lightGlass ? 1 : 0)}|{(showIcon ? 1 : 0)}|{_ringSize:0.##}|{_strokeThickness:0.##}";
        if (key == _lastKey) return;
        _lastKey = key;

        _value.Visibility = Visibility.Collapsed;
        _track.Stroke = lightGlass ? TrackLightBrush : TrackDarkBrush;
        if (usedPercent is double p)
        {
            _arc.Stroke = BrushFor(source, p);
            _arc.Data = BuildArcGeometry(_ringSize, _strokeThickness, clamped / 100.0);
        }
        else
        {
            _arc.Data = null;
        }

        if (showIcon)
        {
            double iconSize = Math.Max(9, Math.Round(_ringSize * 0.43));
            SourceIcons.ApplyTo(source, _icon, _initial, SourceIcons.BrushFor(source), iconSize);
        }
        else
        {
            _icon.Visibility = Visibility.Collapsed;
            _initial.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>Halkayı kalan yüzde yayı (saat 12'den saat yönünde) ve merkezdeki kalan sayı ile günceller.</summary>
    public void UpdateRemaining(string source, double remainingPercent, bool lightGlass)
    {
        double clamped = Math.Clamp(remainingPercent, 0, 100);
        int tenths = (int)Math.Round(clamped * 10);
        int rounded = (int)Math.Round(clamped);
        bool danger = clamped <= 10.0;

        string key = $"R|{source}|{tenths}|{rounded}|{(danger ? 1 : 0)}|{(lightGlass ? 1 : 0)}|{_ringSize:0.##}|{_strokeThickness:0.##}";
        if (key == _lastKey) return;
        _lastKey = key;

        _track.Stroke = lightGlass ? TrackLightBrush : TrackDarkBrush;
        _arc.Stroke = BrushForRemaining(source, clamped);
        _arc.Data = BuildArcGeometry(_ringSize, _strokeThickness, clamped / 100.0);

        _icon.Visibility = Visibility.Collapsed;
        _initial.Visibility = Visibility.Collapsed;

        _value.Text = rounded.ToString(CultureInfo.InvariantCulture);
        _value.FontSize = rounded >= 100 ? 8.5 : 9.5;
        _value.Visibility = Visibility.Visible;
    }

    /// <summary>Limit bilgisi olmayan kaynak: yay yok, iz kaynak renginde soluk, ortada kısa token sayısı.</summary>
    public void UpdateTokens(string source, string text, bool lightGlass)
    {
        string key = $"T|{source}|{text}|{(lightGlass ? 1 : 0)}|{_ringSize:0.##}|{_strokeThickness:0.##}";
        if (key == _lastKey) return;
        _lastKey = key;

        var track = SourceIcons.BrushFor(source).Clone();
        track.Opacity = 0.45;
        track.Freeze();
        _track.Stroke = track;
        _arc.Data = null;
        _icon.Visibility = Visibility.Collapsed;
        _initial.Visibility = Visibility.Collapsed;
        _value.Text = text;
        _value.FontSize = text.Length >= 4 ? 7.5 : 8.5;
        _value.Visibility = Visibility.Visible;
    }

    /// <summary>
    /// Kenar çubuğu halkası: merkezde kaynak simgesi; limit varsa kalan yüzde yayı (≤%10 kırmızı),
    /// limit yoksa kaynak renginde soluk iz (yay yok).
    /// </summary>
    public void UpdateRemainingWithIcon(string source, double? remainingPercent, bool lightGlass)
    {
        int tenths;
        bool danger;
        double clamped = 0;
        if (remainingPercent is double rem)
        {
            clamped = Math.Clamp(rem, 0, 100);
            tenths = (int)Math.Round(clamped * 10);
            danger = clamped <= 10.0;
        }
        else
        {
            tenths = -1;
            danger = false;
        }

        string key = $"RI|{source}|{tenths}|{(danger ? 1 : 0)}|{(lightGlass ? 1 : 0)}|{_ringSize:0.##}|{_strokeThickness:0.##}";
        if (key == _lastKey) return;
        _lastKey = key;

        _value.Visibility = Visibility.Collapsed;
        if (remainingPercent.HasValue)
        {
            _track.Stroke = lightGlass ? TrackLightBrush : TrackDarkBrush;
            _arc.Stroke = BrushForRemaining(source, clamped);
            _arc.Data = BuildArcGeometry(_ringSize, _strokeThickness, clamped / 100.0);
        }
        else
        {
            var track = SourceIcons.BrushFor(source).Clone();
            track.Opacity = lightGlass ? 0.52 : 0.42;
            track.Freeze();
            _track.Stroke = track;
            _arc.Data = null;
        }

        double iconSize = Math.Max(10, Math.Round(_ringSize * 0.44));
        SourceIcons.ApplyTo(source, _icon, _initial, SourceIcons.BrushFor(source), iconSize);
    }

    public static Brush BrushFor(string source, double usedPercent) =>
        usedPercent >= 90.0 ? DangerBrush : SourceIcons.BrushFor(source);

    public static Brush BrushForRemaining(string source, double remainingPercent) =>
        remainingPercent <= 10.0 ? DangerBrush : SourceIcons.BrushFor(source);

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
