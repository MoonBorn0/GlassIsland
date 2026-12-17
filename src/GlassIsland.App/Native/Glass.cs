using System;
using System.Runtime.InteropServices;

namespace GlassIsland.App.Native;

/// <summary>Windows'un akrilik bulanıklığı ve pencere şekli (bölge) yardımcıları.</summary>
internal static class Glass
{
    const int ACCENT_DISABLED = 0;
    const int ACCENT_ENABLE_ACRYLICBLURBEHIND = 4;
    const int RGN_OR = 2;

    [DllImport("gdi32.dll")]
    static extern IntPtr CreateEllipticRgn(int x1, int y1, int x2, int y2);

    [DllImport("gdi32.dll")]
    static extern int CombineRgn(IntPtr hrgnDest, IntPtr hrgnSrc1, IntPtr hrgnSrc2, int fnCombineMode);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool DeleteObject(IntPtr hObject);

    /// <summary>Pencerenin arkasındaki görüntüyü bulanıklaştırır. Renk ARGB (0xAARRGGBB).</summary>
    public static void SetAcrylic(IntPtr hwnd, bool enabled, uint argb)
    {
        // AccentPolicy rengi AABBGGRR bekler.
        uint a = argb >> 24 & 0xFF, r = argb >> 16 & 0xFF, g = argb >> 8 & 0xFF, b = argb & 0xFF;
        var accent = new Win32.AccentPolicy
        {
            AccentState = enabled ? ACCENT_ENABLE_ACRYLICBLURBEHIND : ACCENT_DISABLED,
            AccentFlags = 2,
            GradientColor = a << 24 | b << 16 | g << 8 | r,
        };
        int size = Marshal.SizeOf(accent);
        IntPtr ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(accent, ptr, false);
            var data = new Win32.WindowCompositionAttributeData { Attribute = 19, Data = ptr, SizeOfData = size };
            Win32.SetWindowCompositionAttribute(hwnd, ref data);
        }
        finally { Marshal.FreeHGlobal(ptr); }
    }

    /// <summary>Pencereyi yuvarlak köşeli bir dikdörtgene kırpar (piksel cinsinden). Dışarısı tıklamayı geçirir.</summary>
    public static void SetRoundRegion(IntPtr hwnd, int x, int y, int width, int height, int radius)
    {
        // CreateRoundRectRgn sağ/alt kenarı dahil etmez: +1.
        IntPtr rgn = Win32.CreateRoundRectRgn(x, y, x + width + 1, y + height + 1, radius * 2, radius * 2);
        if (rgn == IntPtr.Zero) return;
        if (Win32.SetWindowRgn(hwnd, rgn, true) == 0) // Sistem bölgenin sahibi olur; başarısızsa sileriz.
            DeleteObject(rgn);
    }

    /// <summary>Pencereyi ana hap ile sağdaki yuvarlak baloncuğun birleşimine kırpar.</summary>
    public static void SetPillWithBubbleRegion(IntPtr hwnd, int x, int y, int width, int height, int radius, int bx, int by, int bSize)
    {
        IntPtr pill = Win32.CreateRoundRectRgn(x, y, x + width + 1, y + height + 1, radius * 2, radius * 2);
        if (pill == IntPtr.Zero) return;
        IntPtr bubble = CreateEllipticRgn(bx, by, bx + bSize + 1, by + bSize + 1);
        if (bubble != IntPtr.Zero)
        {
            CombineRgn(pill, pill, bubble, RGN_OR);
            DeleteObject(bubble);
        }
        if (Win32.SetWindowRgn(hwnd, pill, true) == 0)
            DeleteObject(pill);
    }

    public static void PrepareWindow(IntPtr hwnd)
    {
        var ex = Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE).ToInt64();
        Win32.SetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE, new IntPtr(ex | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE));
        var margins = new Win32.MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
        Win32.DwmExtendFrameIntoClientArea(hwnd, ref margins);
        int pref = Win32.DWMWCP_DONOTROUND;
        Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
    }
}
