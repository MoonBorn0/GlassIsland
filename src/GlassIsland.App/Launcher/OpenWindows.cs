using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using GlassIsland.App.Native;
using GlassIsland.Core;

namespace GlassIsland.App.Launcher;

internal sealed record OpenWindow(LauncherItem Item, IntPtr Handle, uint ProcessId, string? Exe)
{
    public static Dictionary<string, OpenWindow> Scan()
    {
        var windows = new Dictionary<string, OpenWindow>();
        var processes = new Dictionary<uint, (string? Name, string? Exe)>();
        var title = new StringBuilder(4096);
        Win32.EnumWindows((hwnd, data) =>
        {
            if (!Win32.IsWindowVisible(hwnd) || Win32.GetWindow(hwnd, Win32.GW_OWNER) != 0 ||
                Win32.GetWindowThreadProcessId(hwnd, out uint pid) == 0 || pid == Environment.ProcessId ||
                (Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE).ToInt64() & Win32.WS_EX_TOOLWINDOW) != 0 ||
                Win32.GetWindowText(hwnd, title, title.Capacity) == 0) return true;

            if (Win32.DwmGetWindowAttribute(hwnd, Win32.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 &&
                cloaked != 0) return true;

            var name = title.ToString().Trim();
            if (name.Length == 0) return true;
            if (!processes.TryGetValue(pid, out var process))
                processes[pid] = process = Describe(pid);
            var item = new LauncherItem($"hwnd:{hwnd}", name, LauncherItemKind.Window, process.Name);
            windows[item.Id] = new OpenWindow(item, hwnd, pid, process.Exe);
            return true;
        }, IntPtr.Zero);
        return windows;
    }

    static (string?, string?) Describe(uint pid)
    {
        string? name = null, exe = null;
        try
        {
            using var process = Process.GetProcessById((int)pid);
            name = process.ProcessName;
            exe = process.MainModule?.FileName;
            if (exe != null && FileVersionInfo.GetVersionInfo(exe).FileDescription is { Length: > 0 } description)
                name = description;
        }
        catch (Exception) { /* Kapanan veya korumalı işlem. */ }
        return (name, exe);
    }
}
