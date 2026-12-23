using System;
using System.Runtime.InteropServices;
using GlassIsland.App.Native;

namespace GlassIsland.App.Notch;

/// <summary>DWM küçük resmiyle başka bir pencerenin seçili dikdörtgenini adanın üstüne yansıtır.</summary>
internal sealed class VideoThumbnail(nint island) : IDisposable
{
    const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    // DWM_TNP bayrakları: destination=1, source=2, opacity=4, visible=8, clientonly=16.
    const uint FlagDestination = 1;
    const uint FlagSource = 2;
    const uint FlagOpacity = 4;
    const uint FlagVisible = 8;

    nint _thumbnail;
    nint _source;

    /// <summary>Verilen penceredeki kaynak dikdörtgeni adadaki hedef alana yerleştirir.</summary>
    public void Show(nint window, Win32.RECT source, Win32.RECT destination)
    {
        if (_source != window)
        {
            Hide();
            if (DwmRegisterThumbnail(island, window, out _thumbnail) < 0) return;
            _source = window;
        }

        var properties = new ThumbnailProperties
        {
            Flags = FlagDestination | FlagSource | FlagOpacity | FlagVisible,
            Destination = destination,
            Source = AdjustSource(window, source),
            Opacity = 255,
            Visible = 1,
            ClientOnly = 0,
        };
        DwmUpdateThumbnailProperties(_thumbnail, ref properties);
    }

    /// <summary>Etkin küçük resmi kaldırır.</summary>
    public void Hide()
    {
        if (_thumbnail != 0) DwmUnregisterThumbnail(_thumbnail);
        _thumbnail = 0;
        _source = 0;
    }

    public void Dispose() => Hide();

    // DWM yüzeyinin boyu GetWindowRect'ten farklıysa kaynağı görünen çerçeveye (extended frame) göre kaydır.
    Win32.RECT AdjustSource(nint window, Win32.RECT source)
    {
        if (DwmQueryThumbnailSourceSize(_thumbnail, out var size) < 0 || size.X <= 0 || size.Y <= 0)
            return source;
        if (!Win32.GetWindowRect(window, out var windowRect))
            return source;

        int width = windowRect.Right - windowRect.Left;
        int height = windowRect.Bottom - windowRect.Top;
        if ((size.X != width || size.Y != height)
            && DwmGetWindowAttribute(window, DWMWA_EXTENDED_FRAME_BOUNDS, out var frame, Marshal.SizeOf<Win32.RECT>()) == 0)
        {
            int dx = frame.Left - windowRect.Left;
            int dy = frame.Top - windowRect.Top;
            source = new Win32.RECT
            {
                Left = source.Left - dx,
                Top = source.Top - dy,
                Right = source.Right - dx,
                Bottom = source.Bottom - dy,
            };
        }

        int left = Math.Clamp(source.Left, 0, size.X);
        int top = Math.Clamp(source.Top, 0, size.Y);
        int right = Math.Clamp(source.Right, left, size.X);
        int bottom = Math.Clamp(source.Bottom, top, size.Y);
        return right > left && bottom > top
            ? new Win32.RECT { Left = left, Top = top, Right = right, Bottom = bottom }
            : source;
    }

    // dwmapi.h bir baytlık hizalama kullanır; BOOL alanları dört bayttır.
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct ThumbnailProperties
    {
        public uint Flags;
        public Win32.RECT Destination;
        public Win32.RECT Source;
        public byte Opacity;
        public int Visible;
        public int ClientOnly;
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmRegisterThumbnail(nint target, nint source, out nint thumbnail);

    [DllImport("dwmapi.dll")]
    static extern int DwmQueryThumbnailSourceSize(nint thumbnail, out System.Drawing.Point size);

    [DllImport("dwmapi.dll")]
    static extern int DwmUpdateThumbnailProperties(nint thumbnail, ref ThumbnailProperties properties);

    [DllImport("dwmapi.dll")]
    static extern int DwmUnregisterThumbnail(nint thumbnail);

    [DllImport("dwmapi.dll")]
    static extern int DwmGetWindowAttribute(nint hwnd, int attribute, out Win32.RECT value, int size);
}
