using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class StrainWatchTests
{
    static readonly DateTime T0 = new(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
    readonly StrainWatch _watch = new();

    StrainKind? At(double seconds, double cpu, double memory = 50) =>
        _watch.Update(new SystemStats(cpu, memory, 8, 16), T0.AddSeconds(seconds));

    [Fact]
    public void AlertsOnceAfterAMinuteOfHighCpu()
    {
        Assert.Null(At(0, 95));
        Assert.Null(At(58, 97));
        Assert.Equal(StrainKind.Cpu, At(60, 92));
        Assert.Null(At(62, 99));
        Assert.Null(At(4000, 99)); // hiç düşmedi: aynı olay
    }

    [Fact]
    public void SmallDipsDoNotRestartTheMinute_RealDropsDo()
    {
        At(0, 95);
        Assert.Null(At(30, 84));
        Assert.Equal(StrainKind.Cpu, At(60, 95));

        var other = new StrainWatch();
        other.Update(new(95, 50, 8, 16), T0);
        other.Update(new(40, 50, 8, 16), T0.AddSeconds(30));
        Assert.Null(other.Update(new(95, 50, 8, 16), T0.AddSeconds(60)));
    }

    [Fact]
    public void EndingInADipDoesNotAlert()
    {
        At(0, 95);
        Assert.Null(At(60, 85));
    }

    [Fact]
    public void StaysQuietForHalfAnHourAfterAnAlert()
    {
        At(0, 95);
        Assert.NotNull(At(60, 95));
        At(100, 10);
        At(200, 95);
        Assert.Null(At(300, 95));
        Assert.Equal(StrainKind.Cpu, At(60 + 1800, 95));
    }

    [Fact]
    public void MemoryIsWatchedSeparately()
    {
        At(0, 95, 95);
        Assert.Equal(StrainKind.Memory, At(60, 95, 95)); // bellek önce
        Assert.Equal(StrainKind.Cpu, At(62, 95, 95));
        Assert.Null(At(64, 95, 95));
    }

    [Fact]
    public void ResetForgetsTheRunningMinute()
    {
        At(0, 95);
        _watch.Reset();
        Assert.Null(At(60, 95));
    }

    [Fact]
    public void Top_SumsProcessesOfTheSameApp()
    {
        ProcessLoad[] before = [new(1, "chrome.exe", 100, 10), new(2, "chrome.exe", 0, 10), new(3, "oyun.exe", 0, 15)];
        ProcessLoad[] after = [new(1, "chrome.exe", 300, 10), new(2, "Chrome.exe", 100, 10), new(3, "oyun.exe", 250, 15), new(4, "yeni.exe", 50, 1)];
        var cpu = ProcessLoad.TopCpu(before, after, TimeSpan.FromTicks(100), 10)!;
        Assert.Equal(("chrome.exe", 1, 30d), (cpu.Name, cpu.Pid, cpu.Percent));
        var memory = ProcessLoad.TopMemory(after, 100)!;
        Assert.Equal(("chrome.exe", 20d), (memory.Name, memory.Percent));
    }

    [Fact]
    public void Top_SkipsWindowsOwnBookkeepingAndReusedIds()
    {
        ProcessLoad[] before = [new(5, "eski.exe", 900, 1)];
        ProcessLoad[] after = [new(5, "yeni.exe", 10, 1), new(0, "", 5000, 0), new(7, "Memory Compression", 0, 90)];
        Assert.Equal(("yeni.exe", 10d), (ProcessLoad.TopCpu(before, after, TimeSpan.FromTicks(100), 1)!.Name, ProcessLoad.TopCpu(before, after, TimeSpan.FromTicks(100), 1)!.Percent));
        Assert.Equal("yeni.exe", ProcessLoad.TopMemory(after, 100)!.Name);
        Assert.Null(ProcessLoad.TopMemory([], 100));
    }
}
