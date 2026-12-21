using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace GlassIsland.App.Native;

/// <summary>Pencere şekli (bölge) yardımcıları.</summary>
internal static class Glass
{
    const int RGN_OR = 2;
    const int WINDING = 2;

    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X, Y; }

    [DllImport("gdi32.dll")]
    static extern IntPtr CreatePolygonRgn([In] POINT[] lppt, int cPoints, int fnPolyFillMode);

    [DllImport("gdi32.dll")]
    static extern IntPtr CreateRectRgn(int x1, int y1, int x2, int y2);

    [DllImport("gdi32.dll")]
    static extern IntPtr CreateEllipticRgn(int x1, int y1, int x2, int y2);

    [DllImport("gdi32.dll")]
    static extern int CombineRgn(IntPtr hrgnDest, IntPtr hrgnSrc1, IntPtr hrgnSrc2, int fnCombineMode);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool DeleteObject(IntPtr hObject);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetCursorPos(out POINT lpPoint);

    // Yalnızca UI iş parçacığından çağrılır; animasyon karelerinde gereksiz dizi tahsisini önler.
    static POINT[] s_points = new POINT[256];

    /// <summary>
    /// Verilen PathGeometry'yi düzleştirip her figürü cihaz piksellerinde çokgen bölgeye çevirir,
    /// varsa ek fare yakalama dikdörtgeniyle birleştirip pencereye uygular.
    /// </summary>
    public static void SetGeometryRegion(IntPtr hwnd, PathGeometry geometry, double scaleX, double scaleY, Rect? extraRect = null)
    {
        var flat = geometry.GetFlattenedPathGeometry(0.5, ToleranceType.Absolute);
        IntPtr total = IntPtr.Zero;

        foreach (var figure in flat.Figures)
        {
            int count = 0;
            AddPoint(ref count, figure.StartPoint, scaleX, scaleY);

            foreach (var seg in figure.Segments)
            {
                if (seg is PolyLineSegment poly)
                {
                    var pts = poly.Points;
                    for (int i = 0; i < pts.Count; i++)
                        AddPoint(ref count, pts[i], scaleX, scaleY);
                }
                else if (seg is LineSegment line)
                {
                    AddPoint(ref count, line.Point, scaleX, scaleY);
                }
            }

            if (count > 1 && s_points[count - 1].X == s_points[0].X && s_points[count - 1].Y == s_points[0].Y)
                count--;

            if (count < 3) continue;

            IntPtr part = CreatePolygonRgn(s_points, count, WINDING);
            if (part == IntPtr.Zero) continue;

            if (total == IntPtr.Zero)
            {
                total = part;
            }
            else
            {
                CombineRgn(total, total, part, RGN_OR);
                DeleteObject(part);
            }
        }

        if (extraRect is { } er)
        {
            int rx1 = (int)Math.Floor(er.Left * scaleX);
            int ry1 = (int)Math.Floor(er.Top * scaleY);
            int rx2 = (int)Math.Ceiling(er.Right * scaleX);
            int ry2 = (int)Math.Ceiling(er.Bottom * scaleY);
            IntPtr rectRgn = CreateRectRgn(rx1, ry1, rx2, ry2);
            if (rectRgn != IntPtr.Zero)
            {
                if (total == IntPtr.Zero)
                {
                    total = rectRgn;
                }
                else
                {
                    CombineRgn(total, total, rectRgn, RGN_OR);
                    DeleteObject(rectRgn);
                }
            }
        }

        if (total == IntPtr.Zero) return;
        if (Win32.SetWindowRgn(hwnd, total, true) == 0) // Sistem bölgenin sahibi olur; başarısızsa sileriz.
            DeleteObject(total);
    }

    static void AddPoint(ref int count, Point p, double scaleX, double scaleY)
    {
        int x = (int)Math.Round(p.X * scaleX);
        int y = (int)Math.Round(p.Y * scaleY);
        if (count > 0 && s_points[count - 1].X == x && s_points[count - 1].Y == y) return;
        if (count == s_points.Length)
            Array.Resize(ref s_points, s_points.Length * 2);
        s_points[count++] = new POINT { X = x, Y = y };
    }

    /// <summary>Farenin ekran koordinatlarını (fiziksel piksel) döndürür.</summary>
    public static bool TryGetCursorPos(out int x, out int y)
    {
        if (GetCursorPos(out var pt))
        {
            x = pt.X;
            y = pt.Y;
            return true;
        }
        x = y = 0;
        return false;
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
        EnableTransparency(hwnd);
    }

    /// <summary>
    /// Pencerenin boyanmayan yerlerini saydam yapar. DWM yeniden başlayınca (ör. ekran sürücüsü sıfırlanınca) bu ayar
    /// silinir ve o yerler, örneğin dock'ta büyüyen simgenin arkası, siyah görünür; bu yüzden bildirim gelince yenilenir.
    /// </summary>
    public static void EnableTransparency(IntPtr hwnd)
    {
        ExtendFrame(hwnd);
        HwndSource.FromHwnd(hwnd)?.AddHook(s_compositionHook);
    }

    // HwndSource kancayı zayıf başvuruyla tutabildiği için temsilci statik alanda yaşar.
    static readonly HwndSourceHook s_compositionHook = OnCompositionMessage;

    static IntPtr OnCompositionMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x031E /* WM_DWMCOMPOSITIONCHANGED */) ExtendFrame(hwnd);
        return IntPtr.Zero;
    }

    static void ExtendFrame(IntPtr hwnd)
    {
        var margins = new Win32.MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
        Win32.DwmExtendFrameIntoClientArea(hwnd, ref margins);
        int pref = Win32.DWMWCP_DONOTROUND;
        Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
    }
}
