using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using GlassIsland.App.Native;
using GlassIsland.Core;

namespace GlassIsland.App.Dock;

internal sealed class DockBar : IDisposable
{
    const uint New = 0, Remove = 1, QueryPos = 2, SetPos = 3, GetState = 4, SetState = 10;
    const int AutoHide = 1;
    static readonly string Journal = Path.Combine(Path.GetDirectoryName(AppSettings.DefaultPath)!, "dock-taskbar.json");
    sealed record Recovery(bool Changed, int Previous);

    readonly DockWindow _dock;
    readonly HwndSource _source;
    readonly uint _callback = RegisterWindowMessage("GlassIsland.Dock.AppBar");
    readonly uint _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
    readonly DispatcherTimer _timer;
    readonly object _gate = new();
    BarData _data;
    bool _enabled, _registered, _positioning, _suppressed, _ending;

    internal DockBar(DockWindow dock)
    {
        _dock = dock;
        _data = new BarData
        {
            Size = (uint)Marshal.SizeOf<BarData>(), Window = new WindowInteropHelper(dock).EnsureHandle(),
            Callback = _callback, Edge = 3 /* ABE_BOTTOM */
        };
        _source = HwndSource.FromHwnd(_data.Window);
        _source.AddHook(WindowMessage);
        _timer = new DispatcherTimer(DispatcherPriority.Background, dock.Dispatcher) { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => UpdateFullscreen();
        Application.Current.SessionEnding += SessionEnding;
        AppDomain.CurrentDomain.UnhandledException += Unhandled;
        AppDomain.CurrentDomain.ProcessExit += ProcessExit;
    }

    internal void Apply(bool enabled)
    {
        lock (_gate)
        {
            if (_ending) return;
            _enabled = enabled;
            if (enabled)
            {
                if (!_registered) Register();
                UpdateFullscreen();
                _timer.Start();
            }
            else
            {
                _timer.Stop();
                Release();
                if (_suppressed) _dock.SetSuppressed(_suppressed = false);
            }
        }
    }

    void Register()
    {
        if (_callback == 0 || SHAppBarMessage(New, ref _data) == 0)
        {
            Release();
            return;
        }
        _registered = true;
        if (!EnableAutoHide() || !Position()) Release();
    }

    bool Position()
    {
        if (_positioning) return true;
        _positioning = true;
        try
        {
            var monitor = Win32.MonitorFromWindow(0, 1 /* MONITOR_DEFAULTTOPRIMARY */);
            var info = new Win32.MONITORINFO { cbSize = (uint)Marshal.SizeOf<Win32.MONITORINFO>() };
            if (!Win32.GetMonitorInfo(monitor, ref info)) return false;
            int height = (int)Math.Round(64 * GetDpiForWindow(_data.Window) / 96.0);
            if (height <= 0) return false;
            _data.Rect = info.rcMonitor;
            _data.Rect.Top = _data.Rect.Bottom - height;
            if (SHAppBarMessage(QueryPos, ref _data) == 0) return false;
            _data.Rect.Top = _data.Rect.Bottom - height;
            if (SHAppBarMessage(SetPos, ref _data) == 0) return false;
            // The shell reserves the strip but does not move the HWND. Keep the
            // taller transparent animation canvas aligned with its bottom edge.
            if (Win32.GetWindowRect(_data.Window, out var window))
            {
                int canvas = window.Bottom - window.Top;
                if (canvas > 0 && (window.Bottom != _data.Rect.Bottom || window.Left != _data.Rect.Left
                    || window.Right != _data.Rect.Right))
                    SetWindowPos(_data.Window, 0, _data.Rect.Left, _data.Rect.Bottom - canvas,
                        _data.Rect.Right - _data.Rect.Left, canvas, 0x14 /* NOACTIVATE | NOZORDER */);
            }
            return true;
        }
        finally { _positioning = false; }
    }

    int State() => (int)SHAppBarMessage(GetState, ref _data);

    void SetTaskbar(int state)
    {
        var data = _data;
        data.Param = state;
        SHAppBarMessage(SetState, ref data);
    }

    // Write ahead of SETSTATE. A restart with Dock still enabled must keep the
    // original pre-crash value, even when Explorer is already auto-hiding.
    bool EnableAutoHide()
    {
        int state = State();
        if ((state & AutoHide) != 0) return true;
        try
        {
            if (!File.Exists(Journal))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Journal)!);
                File.WriteAllText(Journal + ".tmp", JsonSerializer.Serialize(new Recovery(true, state)));
                File.Move(Journal + ".tmp", Journal);
            }
            else if (ReadRecovery() == null) return false;
            SetTaskbar(state | AutoHide);
            return (State() & AutoHide) != 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return false; }
    }

    static Recovery? ReadRecovery()
    {
        var record = JsonSerializer.Deserialize<Recovery>(File.ReadAllText(Journal));
        return record is { Changed: true, Previous: 0 or 2 } ? record : null;
    }

    void Release()
    {
        if (_registered)
        {
            _registered = false;
            SHAppBarMessage(Remove, ref _data);
        }
        try
        {
            if (!File.Exists(Journal) || ReadRecovery() is not { } saved ||
                Win32.FindWindowEx(0, 0, "Shell_TrayWnd", null) == 0) return;
            if (State() != saved.Previous) SetTaskbar(saved.Previous);
            if (State() == saved.Previous) File.Delete(Journal);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            // Keep the journal for a later retry.
        }
    }

    nint WindowMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == 2 /* WM_DESTROY */ || (message == 0x16 /* WM_ENDSESSION */ && wParam != 0)) End();
        else if (message == _taskbarCreated && message != 0)
        {
            _registered = false;
            Apply(_enabled);
        }
        else if (_registered && ((message == _callback && wParam == 1 /* ABN_POSCHANGED */)
            || message is 0x007E or 0x02E0 /* DISPLAYCHANGE, DPICHANGED */))
        {
            if (!_positioning) _dock.Dispatcher.BeginInvoke(() => { if (_registered) Position(); });
        }
        return 0;
    }

    // The sidebar may be on another monitor. Check the dock's own monitor.
    void UpdateFullscreen()
    {
        var foreground = Win32.GetForegroundWindow();
        var monitor = Win32.MonitorFromWindow(_data.Window, 2);
        var info = new Win32.MONITORINFO { cbSize = (uint)Marshal.SizeOf<Win32.MONITORINFO>() };
        var name = new StringBuilder(256);
        bool fullscreen = foreground != 0 && Win32.GetWindowThreadProcessId(foreground, out uint pid) != 0
            && pid != Environment.ProcessId && Win32.GetClassName(foreground, name, name.Capacity) != 0
            && name.ToString() is not ("Progman" or "WorkerW" or "Shell_TrayWnd")
            && Win32.MonitorFromWindow(foreground, 0) == monitor && Win32.GetMonitorInfo(monitor, ref info)
            && Win32.GetWindowRect(foreground, out var rect) && IslandLayout.CoversMonitor(
                (rect.Left, rect.Top, rect.Right, rect.Bottom),
                (info.rcMonitor.Left, info.rcMonitor.Top, info.rcMonitor.Right, info.rcMonitor.Bottom));
        if (_suppressed != fullscreen) _dock.SetSuppressed(_suppressed = fullscreen);
    }

    void SessionEnding(object sender, SessionEndingCancelEventArgs e) => End();
    void Unhandled(object sender, UnhandledExceptionEventArgs e) { if (e.IsTerminating) End(); }
    void ProcessExit(object? sender, EventArgs e) => End();
    void End()
    {
        lock (_gate)
        {
            _ending = true;
            Release();
        }
    }

    public void Dispose()
    {
        End();
        _timer.Stop();
        Application.Current.SessionEnding -= SessionEnding;
        AppDomain.CurrentDomain.UnhandledException -= Unhandled;
        AppDomain.CurrentDomain.ProcessExit -= ProcessExit;
        if (!_source.IsDisposed) _source.RemoveHook(WindowMessage);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BarData
    {
        public uint Size;
        public nint Window;
        public uint Callback, Edge;
        public Win32.RECT Rect;
        public nint Param;
    }

    [DllImport("shell32.dll")] static extern nuint SHAppBarMessage(uint message, ref BarData data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
}
