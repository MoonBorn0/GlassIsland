using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using GlassIsland.App.Native;
using GlassIsland.Core;

namespace GlassIsland.App.Services;

/// <summary>Tam ekran uygulamalar kendini en üste alabilir; öyle bir pencere varken adayı yeniden öne getirir.</summary>
internal sealed class FullscreenWatcher : IDisposable
{
    readonly IslandWindow _window;
    readonly DispatcherTimer _timer;

    public FullscreenWatcher(IslandWindow window)
    {
        _window = window;
        _timer = new DispatcherTimer(DispatcherPriority.Background, window.Dispatcher)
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
        // 3: ekranı tek başına kullanan (exclusive) oyun; üstüne çizilemez, zorlamak oyunu simge durumuna düşürebilir.
        if (Win32.SHQueryUserNotificationState(out int state) == 0 && state == 3) return;
        var own = new System.Windows.Interop.WindowInteropHelper(_window).Handle;
        if (own == IntPtr.Zero) return;
        bool fullscreen = IsFullscreen(Win32.MonitorFromWindow(own, 2 /*MONITOR_DEFAULTTONEAREST*/));
        _window.SetFullscreen(fullscreen);
        if (fullscreen)
            Win32.SetWindowPos(own, -1 /* HWND_TOPMOST */, 0, 0, 0, 0, 0x13 /* NOSIZE | NOMOVE | NOACTIVATE */);
    }

    /// <summary>Verilen monitörde önde tam ekran bir pencere varsa true.</summary>
    internal static bool IsFullscreen(IntPtr ownMonitor)
    {
        var hwnd = Win32.GetForegroundWindow();
        if (hwnd == IntPtr.Zero || Win32.GetWindowThreadProcessId(hwnd, out uint pid) == 0 ||
            pid == Environment.ProcessId) return false;

        var name = new StringBuilder(256);
        if (Win32.GetClassName(hwnd, name, name.Capacity) == 0 ||
            name.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd") return false;

        var monitor = Win32.MonitorFromWindow(hwnd, 0);
        var info = new Win32.MONITORINFO { cbSize = (uint)Marshal.SizeOf<Win32.MONITORINFO>() };
        if (monitor == IntPtr.Zero || monitor != ownMonitor || !Win32.GetMonitorInfo(monitor, ref info) ||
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
