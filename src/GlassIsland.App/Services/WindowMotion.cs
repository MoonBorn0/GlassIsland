using System.Runtime.InteropServices;
using System;
using System.Threading;
using GlassIsland.App.Native;
using GlassIsland.Core;

namespace GlassIsland.App.Services;

/// <summary>Bir pencerenin görüntüsünü birkaç kez alıp sürekli değişen alanını bulur; pencere örtülüyken de çalışır.</summary>
internal static class WindowMotion
{
    const int SRCCOPY = 0x00CC0020, HALFTONE = 4, DIB_RGB_COLORS = 0, BI_RGB = 0;

    internal static (int Left, int Top, int Right, int Bottom)? Find(nint hwnd, Win32.RECT window,
        (int Left, int Top, int Right, int Bottom) within, Func<bool> stopped)
    {
        int width = window.Right - window.Left, height = window.Bottom - window.Top;
        int cols = Math.Max(1, width / 8), rows = Math.Max(1, height / 8);
        var motion = new MotionArea(cols, rows);
        nint screen = 0, sourceDc = 0, smallDc = 0, sourceBitmap = 0, oldSource = 0, dib = 0, oldSmall = 0;
        try
        {
            screen = GetDC(0);
            sourceDc = CreateCompatibleDC(screen);
            smallDc = CreateCompatibleDC(screen);
            sourceBitmap = CreateCompatibleBitmap(screen, width, height);
            oldSource = SelectObject(sourceDc, sourceBitmap);
            var info = new BitmapInfo { Header = new BitmapInfoHeader { Size = (uint)Marshal.SizeOf<BitmapInfoHeader>(), Width = cols, Height = -rows, Planes = 1, BitCount = 32, Compression = BI_RGB } };
            dib = CreateDIBSection(smallDc, ref info, DIB_RGB_COLORS, out nint bits, 0, 0);
            oldSmall = SelectObject(smallDc, dib);
            int[] luma = new int[cols * rows];
            byte[] frame = new byte[luma.Length];
            for (int capture = 0; capture < 8; capture++)
            {
                if (capture > 0) { Thread.Sleep(250); if (stopped() || !Win32.GetWindowRect(hwnd, out var current) || current.Right-current.Left != width || current.Bottom-current.Top != height) return null; }
                if (!PrintWindow(hwnd, sourceDc, 2)) continue;
                SetStretchBltMode(smallDc, HALFTONE);
                if (!StretchBlt(smallDc, 0, 0, cols, rows, sourceDc, 0, 0, width, height, SRCCOPY)) continue;
                Marshal.Copy(bits, luma, 0, luma.Length);
                for (int i = 0; i < luma.Length; i++) { int px = luma[i]; frame[i] = (byte)(((px & 255) * 29 + ((px >> 8) & 255) * 150 + ((px >> 16) & 255) * 77) >> 8); }
                motion.Add(frame);
                if (capture == 2 && !motion.Any) return null;
            }
            // Pencere 8'e tam bölünmeyebilir; gerçek hücre boyu kullanılır. Sayfa sınırındaki hücre sekme çubuğuna taşmasın diye içeri yuvarlanır.
            double cw = (double)width / cols, ch = (double)height / rows;
            var box = motion.Box(((int)Math.Ceiling((within.Left - window.Left) / cw), (int)Math.Ceiling((within.Top - window.Top) / ch),
                (int)((within.Right - window.Left) / cw), (int)((within.Bottom - window.Top) / ch)));
            return box is { } b ? (window.Left + (int)(b.Left * cw), window.Top + (int)(b.Top * ch),
                window.Left + (int)(b.Right * cw), window.Top + (int)(b.Bottom * ch)) : null;
        }
        finally
        {
            if (oldSource != 0) SelectObject(sourceDc, oldSource);
            if (oldSmall != 0) SelectObject(smallDc, oldSmall);
            if (sourceBitmap != 0) DeleteObject(sourceBitmap);
            if (dib != 0) DeleteObject(dib);
            if (sourceDc != 0) DeleteDC(sourceDc);
            if (smallDc != 0) DeleteDC(smallDc);
            if (screen != 0) ReleaseDC(0, screen);
        }
    }

    [StructLayout(LayoutKind.Sequential)] struct BitmapInfoHeader { public uint Size; public int Width, Height; public ushort Planes, BitCount; public uint Compression, SizeImage; public int XPelsPerMeter, YPelsPerMeter; public uint ClrUsed, ClrImportant; }
    [StructLayout(LayoutKind.Sequential)] struct BitmapInfo { public BitmapInfoHeader Header; public uint Colors; }
    [DllImport("user32.dll")] static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(nint hwnd, nint dc);
    [DllImport("user32.dll")] static extern bool PrintWindow(nint hwnd, nint dc, uint flags);
    [DllImport("gdi32.dll")] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] static extern nint CreateCompatibleBitmap(nint dc, int width, int height);
    [DllImport("gdi32.dll")] static extern nint CreateDIBSection(nint dc, ref BitmapInfo info, uint usage, out nint bits, nint section, uint offset);
    [DllImport("gdi32.dll")] static extern nint SelectObject(nint dc, nint obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] static extern bool StretchBlt(nint dst, int x, int y, int w, int h, nint src, int sx, int sy, int sw, int sh, int op);
    [DllImport("gdi32.dll")] static extern int SetStretchBltMode(nint dc, int mode);
}
