using System.Windows;
using System.Windows.Media;
using GlassIsland.Core;

namespace GlassIsland.App.Native;

/// <summary>Seçili cam rengine göre dolgu ve kenar ışığı fırçaları üretir.</summary>
internal static class GlassPaint
{
    static readonly SolidColorBrush SmokeSwatch = Frozen(Color.FromRgb(0x0E, 0x0F, 0x14));

    public static byte SurfaceAlpha(AppSettings s) => s.Acrylic ? (byte)0xE0 : (byte)0xFF;
    public static byte PopupAlpha(AppSettings s) => s.Acrylic ? (byte)0xF2 : (byte)0xFF;

    /// <summary>Açık camda ya da varsayılan Füme camda null döner; çağıran kendi fırçasını korur.</summary>
    public static Brush? Fill(AppSettings s, byte alpha)
    {
        if (s.LightGlass) return null;
        var tint = IslandLook.Glass(s.GlassColor);
        return tint.Stops.Length == 0 ? null : Gradient(tint, alpha);
    }

    /// <summary>Açık camda ya da varsayılan Füme camda null döner; aksi hâlde renkli kenar ışığı fırçası.</summary>
    public static Brush? Rim(AppSettings s)
    {
        if (s.LightGlass) return null;
        var tint = IslandLook.Glass(s.GlassColor);
        if (tint.Stops.Length == 0) return null;
        var (r, g, b) = tint.Rim;
        var brush = new LinearGradientBrush(
            new GradientStopCollection
            {
                new GradientStop(Color.FromArgb(0xB0, (byte)r, (byte)g, (byte)b), 0),
                new GradientStop(Color.FromArgb(0x50, (byte)r, (byte)g, (byte)b), 0.5),
                new GradientStop(Color.FromArgb(0x70, (byte)r, (byte)g, (byte)b), 1),
            },
            new Point(0, 0),
            new Point(0, 1));
        brush.Freeze();
        return brush;
    }

    /// <summary>Renkli camın üstünde okunan açık vurgu; kırmızı ve pembe yazılar orada seçilmiyor. Diğer camlarda null.</summary>
    public static Brush? LightAccent(AppSettings s)
    {
        if (s.LightGlass) return null;
        var tint = IslandLook.Glass(s.GlassColor);
        return tint.Stops.Length == 0 ? null : Frozen(Color.FromRgb((byte)tint.Rim.R, (byte)tint.Rim.G, (byte)tint.Rim.B));
    }

    /// <summary>Ayarlardaki renk örneği fırçası.</summary>
    public static Brush Swatch(GlassTint tint) =>
        tint.Stops.Length == 0 ? SmokeSwatch : Gradient(tint, 0xFF);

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
