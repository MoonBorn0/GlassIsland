using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Media.Imaging;
using GlassIsland.App.Native;
using GlassIsland.Core;

namespace GlassIsland.App.Capture;

/// <summary>Choose: alan seçilince ne yapılacağı sorulur. Text: seçilen alandaki yazı doğrudan kopyalanır.</summary>
internal enum SnipMode { Choose, Text }

/// <summary>Ekran görüntüsü aracı: ekranların donmuş görüntüsü üstünde alan seçtirir.</summary>
internal static class Snip
{
    static readonly List<SnipWindow> Open = new();

    /// <summary>Arayüz iş parçacığında çağrılır; zaten açıksa yok sayılır.</summary>
    internal static void Start(SnipMode mode, FileShelf shelf)
    {
        if (Open.Count > 0) return;
        try
        {
            var windows = WindowFrames();
            Open.AddRange(Screen.AllScreens.Select(s => new SnipWindow(mode, shelf, s.Bounds, Grab(s.Bounds), windows)));
            foreach (var window in Open) window.Cover();
            var cursor = Cursor.Position;
            Open.FirstOrDefault(w => w.Monitor.Contains(cursor))?.TakeFocus();
        }
        catch
        {
            Close(); // yarım kalmış bir örtü ekranda kalmasın
            throw;
        }
    }

    internal static void Close()
    {
        var windows = Open.ToArray();
        Open.Clear();
        foreach (var window in windows) window.Close();
    }

    static BitmapSource Grab(Rectangle bounds)
    {
        using var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppRgb);
        using (var graphics = Graphics.FromImage(bitmap)) graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
        var data = bitmap.LockBits(new Rectangle(Point.Empty, bounds.Size), ImageLockMode.ReadOnly, bitmap.PixelFormat);
        try
        {
            var image = BitmapSource.Create(data.Width, data.Height, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null,
                data.Scan0, data.Stride * data.Height, data.Stride);
            image.Freeze();
            return image;
        }
        finally { bitmap.UnlockBits(data); }
    }

    /// <summary>Tıklayınca seçilebilecek pencereler, en öndeki önce; gölgeleri hariç.</summary>
    static List<Rectangle> WindowFrames()
    {
        var frames = new List<Rectangle>();
        Win32.EnumWindows((hwnd, _) =>
        {
            if (Win32.IsWindowVisible(hwnd) && !Win32.IsIconic(hwnd)
                && Win32.GetWindowThreadProcessId(hwnd, out uint process) != 0 && process != Environment.ProcessId
                && !(Win32.DwmGetWindowAttribute(hwnd, Win32.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
                && DwmGetWindowAttribute(hwnd, 9 /* DWMWA_EXTENDED_FRAME_BOUNDS */, out var r, Marshal.SizeOf<Win32.RECT>()) == 0
                && r.Right - r.Left > 8 && r.Bottom - r.Top > 8)
                frames.Add(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom));
            return true;
        }, 0);
        return frames;
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmGetWindowAttribute(nint hwnd, int attribute, out Win32.RECT value, int size);
}
