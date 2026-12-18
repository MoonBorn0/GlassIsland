using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using GlassIsland.App.Native;

namespace GlassIsland.App.Dock;

// Explorer owns this window. Never hide it until a separate process has
// opened our process handle and can undo the change after a forced exit.
internal sealed class TaskbarGuard : IDisposable
{
    readonly string _name = @"Local\GlassIsland.Taskbar." + Guid.NewGuid().ToString("N");
    readonly EventWaitHandle _ready, _stop;
    Process? _child;
    readonly HashSet<nint> _hidden = new();

    TaskbarGuard()
    {
        _ready = new(false, EventResetMode.ManualReset, _name);
        _stop = new(false, EventResetMode.ManualReset, _name + ".stop");
    }

    internal static TaskbarGuard? Start()
    {
        if (Environment.ProcessPath is not { } exe) return null;
        var guard = new TaskbarGuard();
        try
        {
            var start = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
            if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                start.ArgumentList.Add(typeof(App).Assembly.Location);
            start.ArgumentList.Add("--taskbar-guard");
            start.ArgumentList.Add(Environment.ProcessId.ToString());
            start.ArgumentList.Add(guard._name);
            guard._child = Process.Start(start);
            if (guard._child != null) return guard;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException) { }
        guard.Dispose();
        return null;
    }

    static IEnumerable<(nint Handle, bool Primary)> Trays()
    {
        var tray = Win32.FindExplorerWindow("Shell_TrayWnd");
        if (tray != 0) yield return (tray, true);
        tray = 0;
        while ((tray = Win32.FindWindowEx(0, tray, "Shell_SecondaryTrayWnd", null)) != 0)
            yield return (tray, false);
    }

    internal void Hide(DockDisplays? displays)
    {
        if (_child is not { HasExited: false } || !_ready.WaitOne(0))
        {
            Show();
            return;
        }
        _hidden.RemoveWhere(hwnd => !Win32.IsWindow(hwnd));
        foreach (var (tray, primary) in Trays())
        {
            if (!primary && displays?.Covers(Win32.MonitorFromWindow(tray, 2)) != true)
            {
                if (_hidden.Remove(tray)) Win32.ShowWindow(tray, 8);
                continue;
            }
            if (!Win32.IsWindowVisible(tray)) continue;
            _hidden.Add(tray);
            Win32.ShowWindow(tray, 0 /* SW_HIDE */);
        }
    }

    internal void Show()
    {
        foreach (var (tray, _) in Trays())
            if (_hidden.Contains(tray)) Win32.ShowWindow(tray, 8 /* SW_SHOWNA */);
        _hidden.Clear();
    }

    public void Dispose()
    {
        Show();
        _stop.Set();
        _child?.Dispose();
        _stop.Dispose();
        _ready.Dispose();
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")] static extern bool PostMessage(nint hwnd, uint message, nint wParam, nint lParam);

    internal static void Watch(string id, string name)
    {
        if (!int.TryParse(id, out int pid) || !name.StartsWith(@"Local\GlassIsland.Taskbar.", StringComparison.Ordinal)) return;
        try
        {
            using var ready = EventWaitHandle.OpenExisting(name);
            using var stop = EventWaitHandle.OpenExisting(name + ".stop");
            using var parent = Process.GetProcessById(pid);
            if (parent.HasExited) return;
            ready.Set();
            while (!parent.WaitForExit(500))
                if (stop.WaitOne(0)) return;
            if (stop.WaitOne(0)) return;

            // A newly launched instance may already be managing the taskbar.
            using var single = new Mutex(true, @"Local\GlassIsland.SingleInstance", out bool first);
            if (!first) return;
            foreach (var (tray, _) in Trays()) Win32.ShowWindow(tray, 8);
            DockBar.RestoreState(new() { Size = (uint)Marshal.SizeOf<DockBar.BarData>() });
            // GlassIsland tepsi sunucusuydu: uygulamalar simgelerini Explorer'a yeniden eklesin.
            uint created = RegisterWindowMessage("TaskbarCreated");
            if (created != 0) PostMessage(0xFFFF /* HWND_BROADCAST */, created, 0, 0);
        }
        catch (Exception e) when (e is WaitHandleCannotBeOpenedException or ArgumentException
            or InvalidOperationException or Win32Exception or UnauthorizedAccessException or IOException) { }
    }
}
