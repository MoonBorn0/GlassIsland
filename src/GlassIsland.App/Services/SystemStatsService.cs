using System;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using GlassIsland.App.Native;
using GlassIsland.Core;

namespace GlassIsland.App.Services;

internal sealed class SystemStatsService(IslandWindow window) : IDisposable
{
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    CpuTimes? _previous;
    SystemStats? _shown;

    public void Start()
    {
        _timer.Tick += Sample;
        Sample(null, EventArgs.Empty);
        _timer.Start();
    }

    void Sample(object? sender, EventArgs args)
    {
        if (!Win32.GetSystemTimes(out var idle, out var kernel, out var user)) return;
        var current = new CpuTimes(idle, kernel, user);
        var cpu = _previous is { } previous ? current.PercentSince(previous) : null;
        _previous = current;
        var memory = new Win32.MEMORYSTATUSEX { Length = (uint)Marshal.SizeOf<Win32.MEMORYSTATUSEX>() };
        if (cpu == null || !Win32.GlobalMemoryStatusEx(ref memory) || memory.TotalPhys == 0) return;
        const double gb = 1024d * 1024 * 1024;
        var used = memory.TotalPhys - memory.AvailPhys;
        var stats = new SystemStats(cpu.Value, 100d * used / memory.TotalPhys, used / gb, memory.TotalPhys / gb);
        window.Machine.SetSystemStats(stats);
        if (_shown != null && Math.Abs(stats.CpuPercent - _shown.CpuPercent) < 1 &&
            Math.Abs(stats.MemoryPercent - _shown.MemoryPercent) < 1) return;
        _shown = stats;
        window.Refresh();
    }

    public void Dispose()
    {
        _timer.Stop();
        _timer.Tick -= Sample;
    }
}
