using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using GlassIsland.App.Dock;
using GlassIsland.Core;

namespace GlassIsland.App.Services;

/// <summary>Bilgisayarı en çok hangi uygulamanın yorduğunu bulur. Yalnızca uyarı gerektiğinde çalışır.</summary>
internal static class ProcessLoads
{
    [DllImport("ntdll.dll")]
    static extern int NtQuerySystemInformation(int infoClass, IntPtr buffer, int length, out int needed);

    const int SystemProcessInformation = 5, LengthMismatch = unchecked((int)0xC0000004);

    /// <summary>Uyarı kartı; uygulama bulunamazsa yalnızca doluluk yazar.</summary>
    public static async Task<AppNotice> Describe(StrainKind kind, SystemStats stats)
    {
        ProcessLoad.App? top;
        if (kind == StrainKind.Memory)
            top = ProcessLoad.TopMemory(Read(), stats.MemoryTotalGb * 1024 * 1024 * 1024);
        else
        {
            var clock = Stopwatch.StartNew();
            var before = Read();
            await Task.Delay(3000).ConfigureAwait(false);
            var after = Read();
            top = ProcessLoad.TopCpu(before, after, clock.Elapsed, Environment.ProcessorCount);
        }
        var title = kind == StrainKind.Memory ? Lang.F("Bellek {0} dolu", Lang.Percent(stats.MemoryPercent))
            : Lang.F("İşlemci {0} dolu", Lang.Percent(stats.CpuPercent));
        var body = top == null ? Lang.T("Görev Yöneticisi'ni aç")
            : Lang.F("En çok {0} kullanıyor: {1}", FriendlyName(top), Lang.Percent(top.Percent));
        return new AppNotice(title, body, null, OpensTaskManager: true);
    }

    static string FriendlyName(ProcessLoad.App app)
    {
        if (app.Name.StartsWith("vmmem", StringComparison.OrdinalIgnoreCase)) return "WSL / Docker";
        try
        {
            if (DockInventory.ImagePath((uint)app.Pid) is { } path &&
                FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim() is { Length: > 0 and <= 40 } description) return description;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return Path.GetFileNameWithoutExtension(app.Name);
    }

    /// <summary>Bütün işlemler tek çağrıda; yönetici olarak çalışanlar da görünür.</summary>
    internal static List<ProcessLoad> Read()
    {
        int length = 1 << 20;
        while (true)
        {
            var buffer = Marshal.AllocHGlobal(length);
            try
            {
                int status = NtQuerySystemInformation(SystemProcessInformation, buffer, length, out int needed);
                if (status == LengthMismatch) { length = Math.Max(needed, length) + (1 << 16); continue; }
                return status == 0 ? Parse(buffer) : new();
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
    }

    // SYSTEM_PROCESS_INFORMATION, 64 bit yerleşimi.
    static List<ProcessLoad> Parse(IntPtr entry)
    {
        var list = new List<ProcessLoad>();
        while (true)
        {
            int next = Marshal.ReadInt32(entry);
            int nameBytes = (ushort)Marshal.ReadInt16(entry, 56);
            var name = nameBytes == 0 ? "" : Marshal.PtrToStringUni(Marshal.ReadIntPtr(entry, 64), nameBytes / 2);
            list.Add(new((int)Marshal.ReadInt64(entry, 80), name,
                CpuTicks: Marshal.ReadInt64(entry, 40) + Marshal.ReadInt64(entry, 48), MemoryBytes: Marshal.ReadInt64(entry, 8)));
            if (next == 0) return list;
            entry += next;
        }
    }
}
