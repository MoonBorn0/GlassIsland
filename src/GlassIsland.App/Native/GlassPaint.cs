using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using GlassIsland.Core;

namespace GlassIsland.App.Native;

/// <summary>Seçili cam rengine göre dolgu ve kenar ışığı fırçaları üretir.</summary>
internal static class GlassPaint
{
    static readonly SolidColorBrush SmokeSwatch = Frozen(Color.FromRgb(0x0E, 0x0F, 0x14));
    // Tamamen 0 değil: fare yakalama (hit-testing) çalışsın.
    static readonly SolidColorBrush ClearFill = Frozen(Color.FromArgb(0x01, 0, 0, 0));
    static readonly LinearGradientBrush ClearRim = FrozenRim((255, 255, 255), 0xB0, 0x50, 0x80);
    static readonly Effect ClearTextShadow = FrozenShadow();
    static readonly Brush ClearSwatch = FrozenClearSwatch();

    public static byte SurfaceAlpha(AppSettings s) => s.Acrylic ? (byte)0xE0 : (byte)0xFF;
    public static byte PopupAlpha(AppSettings s) => s.Acrylic ? (byte)0xF2 : (byte)0xFF;

    /// <summary>Seçili cam tamamen şeffaf mı (açık cam kapalıyken).</summary>
    public static bool IsClear(AppSettings s) => !s.LightGlass && IslandLook.Glass(s.GlassColor).Clear;

    /// <summary>Şeffaf camda yazı dolu büyük ekranların koyu zemini: 0 tamamen şeffaf, 1 arkadaki yazıları bastıracak kadar koyu.</summary>
    public static Brush ClearBacking(double amount) => amount <= 0 ? ClearFill
        : Frozen(Color.FromArgb((byte)(1 + 0xDF * System.Math.Min(amount, 1)), 0x0E, 0x0F, 0x14));

    /// <summary>Açık camda ya da varsayılan Füme camda null döner; çağıran kendi fırçasını korur.</summary>
    public static Brush? Fill(AppSettings s, byte alpha)
    {
        if (s.LightGlass) return null;
        var tint = IslandLook.Glass(s.GlassColor);
        if (tint.Clear) return ClearFill;
        return tint.Stops.Length == 0 ? null : Gradient(tint, alpha);
    }

    /// <summary>Yazı dolu panellerin dolgusu: Fill gibi, ama şeffaf camda okunması için koyu zeminli.</summary>
    public static Brush? PanelFill(AppSettings s, byte alpha) => IsClear(s) ? ClearBacking(1) : Fill(s, alpha);

    /// <summary>Açık camda ya da varsayılan Füme camda null döner; aksi hâlde kenar ışığı fırçası.</summary>
    public static Brush? Rim(AppSettings s)
    {
        if (s.LightGlass) return null;
        var tint = IslandLook.Glass(s.GlassColor);
        if (tint.Clear) return ClearRim;
        if (tint.Stops.Length == 0) return null;
        return FrozenRim(tint.Rim, 0xB0, 0x50, 0x70);
    }

    /// <summary>Şeffaf camda beyaz yazıyı her zeminde okunur kılan koyu gölge; tek kat yetmediği için hem içeriğe hem dışına verilir. Diğer camlarda null.</summary>
    public static Effect? TextShadow(AppSettings s) => IsClear(s) ? ClearTextShadow : null;

    /// <summary>Renkli camın üstünde okunan açık vurgu; kırmızı ve pembe yazılar orada seçilmiyor. Diğer camlarda null.</summary>
    public static Brush? LightAccent(AppSettings s)
    {
        if (s.LightGlass) return null;
        var tint = IslandLook.Glass(s.GlassColor);
        return tint.Stops.Length == 0 && !tint.Clear ? null : Frozen(Color.FromRgb((byte)tint.Rim.R, (byte)tint.Rim.G, (byte)tint.Rim.B));
    }

    /// <summary>Ayarlardaki renk örneği fırçası.</summary>
    public static Brush Swatch(GlassTint tint) =>
        tint.Clear ? ClearSwatch : tint.Stops.Length == 0 ? SmokeSwatch : Gradient(tint, 0xFF);

    static LinearGradientBrush FrozenRim((int R, int G, int B) rgb, byte top, byte mid, byte bottom)
    {
        var brush = new LinearGradientBrush(
            new GradientStopCollection
            {
                new GradientStop(Color.FromArgb(top, (byte)rgb.R, (byte)rgb.G, (byte)rgb.B), 0),
                new GradientStop(Color.FromArgb(mid, (byte)rgb.R, (byte)rgb.G, (byte)rgb.B), 0.5),
                new GradientStop(Color.FromArgb(bottom, (byte)rgb.R, (byte)rgb.G, (byte)rgb.B), 1),
            },
            new Point(0, 0),
            new Point(0, 1));
        brush.Freeze();
        return brush;
    }

    static Effect FrozenShadow()
    {
        var effect = new DropShadowEffect
        {
            Color = Colors.Black,
            ShadowDepth = 0,
            BlurRadius = 4,
            Opacity = 1,
        };
        effect.Freeze();
        return effect;
    }

    static DrawingBrush FrozenClearSwatch()
    {
        var pen = new Pen(Frozen(Color.FromArgb(0xA0, 0xFF, 0xFF, 0xFF)), 0.08);
        pen.Freeze();
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing { Brush = Brushes.Transparent, Geometry = new RectangleGeometry(new Rect(0, 0, 1, 1)) });
        group.Children.Add(new GeometryDrawing { Pen = pen, Geometry = new LineGeometry(new Point(0, 1), new Point(1, 0)) });
        group.Freeze();
        var brush = new DrawingBrush(group) { Stretch = Stretch.Fill };
        brush.Freeze();
        return brush;
    }

    static Brush Gradient(GlassTint tint, byte alpha)
    {
        var stops = tint.Stops;
        if (stops.Length == 1)
            return Frozen(Color.FromArgb(alpha, (byte)stops[0].R, (byte)stops[0].G, (byte)stops[0].B));

        LinearGradientBrush brush;
        if (stops.Length >= 3)
        {
            brush = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(alpha, (byte)stops[0].R, (byte)stops[0].G, (byte)stops[0].B), 0),
                    new GradientStop(Color.FromArgb(alpha, (byte)stops[1].R, (byte)stops[1].G, (byte)stops[1].B), 0.52),
                    new GradientStop(Color.FromArgb(alpha, (byte)stops[2].R, (byte)stops[2].G, (byte)stops[2].B), 1),
                },
                new Point(0, 0),
                new Point(1, 0.35));
        }
        else
        {
            brush = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(alpha, (byte)stops[0].R, (byte)stops[0].G, (byte)stops[0].B), 0),
                    new GradientStop(Color.FromArgb(alpha, (byte)stops[1].R, (byte)stops[1].G, (byte)stops[1].B), 1),
                },
                new Point(0, 0),
                new Point(0, 1));
        }
        brush.Freeze();
        return brush;
    }

    static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
