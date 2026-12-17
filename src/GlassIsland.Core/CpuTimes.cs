namespace GlassIsland.Core;

public readonly record struct CpuTimes(ulong Idle, ulong Kernel, ulong User)
{
    public double? PercentSince(CpuTimes previous)
    {
        if (Idle < previous.Idle || Kernel < previous.Kernel || User < previous.User) return null;
        // Windows çekirdek süresine boşta geçen süreyi de ekler.
        double total = (double)(Kernel - previous.Kernel) + (User - previous.User);
        if (total == 0) return null;
        return Math.Clamp(100 * (total - (Idle - previous.Idle)) / total, 0, 100);
    }
}
