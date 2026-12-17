using System;
using System.Windows.Threading;
using GlassIsland.App.Native;

namespace GlassIsland.App.Services;

/// <summary>
/// (Deneysel) Windows'un kendi ses kutusunu gizler. Eski tip ses kutusunda çalışır;
/// bazı Windows 11 sürümlerinde kutu farklı olduğundan etkisi olmayabilir.
/// </summary>
internal sealed class NativeOsdHider
{
    readonly Dispatcher _dispatcher;
    public NativeOsdHider(Dispatcher dispatcher) => _dispatcher = dispatcher;

    /// <summary>Ses değiştiğinde çağrılır: kutu biraz gecikmeli çıktığı için birkaç kez dener.</summary>
    public void HideSoon()
    {
        foreach (var ms in new[] { 0, 80, 250, 600 })
        {
            var t = new DispatcherTimer(DispatcherPriority.Normal, _dispatcher) { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += (_, _) => { t.Stop(); HideNow(); };
            t.Start();
        }
    }

    static void HideNow()
    {
        IntPtr host = IntPtr.Zero;
        while ((host = Win32.FindWindowEx(IntPtr.Zero, host, "NativeHWNDHost", null)) != IntPtr.Zero)
        {
            if (Win32.FindWindowEx(host, IntPtr.Zero, "DirectUIHWND", null) != IntPtr.Zero && Win32.IsWindowVisible(host))
                Win32.ShowWindow(host, Win32.SW_HIDE);
        }
    }
}
