namespace GlassIsland.Core;

public enum StrainKind { Memory, Cpu }

/// <summary>İşlemci ya da bellek bir dakika boyunca doluysa bir kez haber verir; kısa düşüşler süreyi bozmaz.</summary>
public sealed class StrainWatch
{
    public const double High = 90, Released = 80;
    public static readonly TimeSpan Hold = TimeSpan.FromMinutes(1), Quiet = TimeSpan.FromMinutes(30);

    sealed class Track
    {
        public DateTime? Since;
        public bool Told;
        public DateTime QuietUntil;
    }

    readonly Track _memory = new(), _cpu = new();

    public StrainKind? Update(SystemStats stats, DateTime now)
    {
        // İkisi de her ölçümde işlensin; aynı anda dolarlarsa diğeri sonraki ölçümde söylenir.
        bool memory = Check(_memory, stats.MemoryPercent, now), cpu = Check(_cpu, stats.CpuPercent, now);
        if (!memory && !cpu) return null;
        var told = memory ? _memory : _cpu;
        told.Told = true;
        told.QuietUntil = now + Quiet;
        return memory ? StrainKind.Memory : StrainKind.Cpu;
    }

    /// <summary>Süren ölçümü unutur (ayar kapalı ya da Rahatsız Etmeyin açık).</summary>
    public void Reset() => _memory.Since = _cpu.Since = null;

    static bool Check(Track track, double percent, DateTime now)
    {
        if (percent < Released) { track.Since = null; track.Told = false; }
        else if (percent >= High) track.Since ??= now;
        return percent >= High && !track.Told && now >= track.QuietUntil && now - track.Since >= Hold;
    }
}

/// <summary>Bir işlemin o ana kadarki işlemci süresi ve kendine ait belleği.</summary>
public sealed record ProcessLoad(int Pid, string Name, long CpuTicks, long MemoryBytes)
{
    /// <param name="Pid">Uygulamanın en çok kullanan işlemi (adını bulmak için).</param>
    public sealed record App(string Name, int Pid, double Percent);

    /// <summary>İki ölçüm arasında işlemciyi en çok kullanan uygulama.</summary>
    public static App? TopCpu(IEnumerable<ProcessLoad> before, IEnumerable<ProcessLoad> after, TimeSpan elapsed, int cores)
    {
        var old = before.ToDictionary(p => p.Pid);
        // Numarası yeniden kullanılan işlem yeni sayılır.
        return Top(after, p => old.TryGetValue(p.Pid, out var o) && o.CpuTicks <= p.CpuTicks ? p.CpuTicks - o.CpuTicks : p.CpuTicks,
            (double)elapsed.Ticks * cores);
    }

    public static App? TopMemory(IEnumerable<ProcessLoad> processes, double totalBytes) => Top(processes, p => p.MemoryBytes, totalBytes);

    static App? Top(IEnumerable<ProcessLoad> processes, Func<ProcessLoad, long> use, double total) =>
        processes.Where(p => p.Pid != 0 && p.Name != "Memory Compression") // boşta bekleme ve sıkıştırılmış bellek uygulama değil
            .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new App(g.Key, g.MaxBy(use)!.Pid, 100 * g.Sum(use) / total))
            .MaxBy(a => a.Percent);
}
