using System;
using System.Runtime.InteropServices;

namespace GlassIsland.App.Services;

internal enum PowerMode { Efficiency, Balanced, Performance }

/// <summary>Windows güç modu ile ekran/uyku süreleri. Süreler şu anki kaynağa (prizde ya da pilde) aittir. Hata fırlatmaz.</summary>
internal static class PowerSettings
{
    static readonly Guid Efficiency = new("961cc777-2547-4f9d-8174-7d86181b8a7a"), Performance = new("ded574b5-45a0-4f42-8737-46345c09c238");
    static readonly Guid Video = new("7516b95f-f776-4464-8c53-06167f40cc99"), VideoIdle = new("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e");
    static readonly Guid Sleep = new("238c9fa8-0aad-41ed-83f4-97be242c8f20"), StandbyIdle = new("29f6c1db-86da-48c5-9fdb-f2b67b1f44da");

    /// <summary>Okunamıyorsa null.</summary>
    internal static PowerMode? GetMode()
    {
        try
        {
            if (PowerGetEffectiveOverlayScheme(out var id) != 0) return null;
            return id == Efficiency ? PowerMode.Efficiency : id == Performance ? PowerMode.Performance : PowerMode.Balanced;
        }
        catch (EntryPointNotFoundException) { return null; }
    }

    internal static bool SetMode(PowerMode mode)
    {
        try { return PowerSetActiveOverlayScheme(mode switch { PowerMode.Efficiency => Efficiency, PowerMode.Performance => Performance, _ => Guid.Empty }) == 0; }
        catch (EntryPointNotFoundException) { return false; }
    }

    internal static bool OnBattery() => System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline;

    /// <summary>Saniye; 0 = hiçbir zaman; okunamıyorsa null.</summary>
    internal static int? GetScreenTimeout() => Read(Video, VideoIdle);
    internal static bool SetScreenTimeout(int seconds) => Write(Video, VideoIdle, seconds);
    internal static int? GetSleepTimeout() => Read(Sleep, StandbyIdle);
    internal static bool SetSleepTimeout(int seconds) => Write(Sleep, StandbyIdle, seconds);

    static int? Read(Guid group, Guid setting) => WithScheme<int?>(null, scheme =>
        (OnBattery() ? PowerReadDCValueIndex(0, scheme, ref group, ref setting, out uint value) : PowerReadACValueIndex(0, scheme, ref group, ref setting, out value)) == 0
            ? (int)Math.Min(value, int.MaxValue) : null);

    static bool Write(Guid group, Guid setting, int seconds) => WithScheme(false, scheme =>
        (OnBattery() ? PowerWriteDCValueIndex(0, scheme, ref group, ref setting, (uint)seconds) : PowerWriteACValueIndex(0, scheme, ref group, ref setting, (uint)seconds)) == 0
            && PowerSetActiveScheme(0, scheme) == 0);

    static T WithScheme<T>(T fallback, Func<nint, T> run)
    {
        if (PowerGetActiveScheme(0, out var scheme) != 0) return fallback;
        try { return run(scheme); }
        finally { LocalFree(scheme); }
    }

    [DllImport("powrprof.dll")] static extern uint PowerGetEffectiveOverlayScheme(out Guid id);
    [DllImport("powrprof.dll")] static extern uint PowerSetActiveOverlayScheme(Guid id);
    [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(nint root, out nint scheme);
    [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(nint root, nint scheme);
    [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(nint root, nint scheme, ref Guid group, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] static extern uint PowerReadDCValueIndex(nint root, nint scheme, ref Guid group, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] static extern uint PowerWriteACValueIndex(nint root, nint scheme, ref Guid group, ref Guid setting, uint value);
    [DllImport("powrprof.dll")] static extern uint PowerWriteDCValueIndex(nint root, nint scheme, ref Guid group, ref Guid setting, uint value);
    [DllImport("kernel32.dll")] static extern nint LocalFree(nint memory);
}
