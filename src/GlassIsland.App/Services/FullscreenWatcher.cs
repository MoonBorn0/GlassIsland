using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;
using GlassIsland.App.Native;
using GlassIsland.Core;

namespace GlassIsland.App.Services;

internal sealed class FullscreenWatcher : IDisposable
{
    readonly SidebarWindow _sidebar;
    readonly DispatcherTimer _timer;
    bool _suppressed;

    public FullscreenWatcher(SidebarWindow sidebar)
    {
        _sidebar = sidebar;
        _timer = new DispatcherTimer(DispatcherPriority.Background, sidebar.Dispatcher)
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _timer.Tick += OnTick;
    }

    public void Start()
    {
        Update();
        _timer.Start();
    }

    void OnTick(object? sender, EventArgs e) => Update();

    void Update()
    {
        var own = new System.Windows.Interop.WindowInteropHelper(_sidebar).Handle;
        bool fullscreen = IsFullscreen(own == IntPtr.Zero ? IntPtr.Zero : Win32.MonitorFromWindow(own, 2 /*MONITOR_DEFAULTTONEAREST*/));
        if (fullscreen == _suppressed) return;
        _sidebar.SetSuppressed(fullscreen);
        _suppressed = fullscreen;
    }

    /// <summary>Yalnızca çubuğun bulunduğu monitörde tam ekran bir pencere varsa true (ikinci ekrandaki video çubuğu gizlemesin).</summary>
    static bool IsFullscreen(IntPtr sidebarMonitor)
    {
        var hwnd = Win32.GetForegroundWindow();
        if (hwnd == IntPtr.Zero || Win32.GetWindowThreadProcessId(hwnd, out uint pid) == 0 ||
            pid == Environment.ProcessId) return false;

        var name = new StringBuilder(256);
        if (Win32.GetClassName(hwnd, name, name.Capacity) == 0 ||
            name.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd") return false;

        var monitor = Win32.MonitorFromWindow(hwnd, 0);
        var info = new Win32.MONITORINFO { cbSize = (uint)Marshal.SizeOf<Win32.MONITORINFO>() };
        if (monitor == IntPtr.Zero || monitor != sidebarMonitor || !Win32.GetMonitorInfo(monitor, ref info) ||
            !Win32.GetWindowRect(hwnd, out var window)) return false;

        var screen = info.rcMonitor;
        return !Win32.IsZoomed(hwnd) && IslandLayout.CoversMonitor(
            (window.Left, window.Top, window.Right, window.Bottom),
            (screen.Left, screen.Top, screen.Right, screen.Bottom));
    }

    public void Dispose()
    {
        _timer.Stop();
        _timer.Tick -= OnTick;
    }
}
