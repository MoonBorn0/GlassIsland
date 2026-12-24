using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using GlassIsland.Core;

namespace GlassIsland.App.Services;

/// <summary>
/// Windows görev çubuğunun (Shell_TrayWnd ve ikinci ekranlardaki Shell_SecondaryTrayWnd) arka planını
/// SetWindowCompositionAttribute ile GlassIsland rengine boyar. Explorer kendi stilini zaman zaman geri yüklediği için
/// 2 saniyede bir yeniden uygulanır. Kapatılınca / uygulama çıkarken varsayılana döner.
/// </summary>
internal sealed class TaskbarTintService : IDisposable
{
    readonly DispatcherTimer _timer;
    AppSettings _settings;
    bool _applied;

    public TaskbarTintService(AppSettings settings, Dispatcher dispatcher)
    {
        _settings = settings;
        _timer = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (_, _) => Tick(), dispatcher);
    }

    public void Start() => ApplySettings(_settings);

    public void ApplySettings(AppSettings settings)
    {
        _settings = settings;
        Tick();
        _timer.IsEnabled = settings.TaskbarTint;
    }

    void Tick()
    {
        if (_settings.TaskbarTint)
        {
            // ABGR: şeffaf camda tamamen saydam; diğerlerinde saydamlık "Cam efekti" ayarına bağlı.
            uint color = TaskbarArgb(_settings);
            foreach (var h in Taskbars()) Apply(h, AccentTransparentGradient, color);
            _applied = true;
        }
        else if (_applied)
        {
            Restore();
        }
    }

    static uint TaskbarArgb(AppSettings settings)
    {
        if (!settings.LightGlass && IslandLook.Glass(settings.GlassColor).Clear) return 0;
        uint alpha = settings.Acrylic ? 0xB0u : 0xF0u;
        return (alpha << 24) | TaskbarColor(settings);
    }

    static uint TaskbarColor(AppSettings settings)
    {
        if (settings.LightGlass) return 0xF8F5F4u;
        var stops = IslandLook.Glass(settings.GlassColor).Stops;
        if (stops.Length == 0) return 0x140F0Eu;
        int r = 0, g = 0, b = 0;
        foreach (var s in stops) { r += s.R; g += s.G; b += s.B; }
        r /= stops.Length;
        g /= stops.Length;
        b /= stops.Length;
        return ((uint)b << 16) | ((uint)g << 8) | (uint)r;
    }

    void Restore()
    {
        foreach (var h in Taskbars()) Apply(h, AccentDisabled, 0);
        _applied = false;
    }

    static IEnumerable<IntPtr> Taskbars()
    {
        var main = Native.Win32.FindExplorerWindow("Shell_TrayWnd");
        if (main != IntPtr.Zero) yield return main;
        IntPtr h = IntPtr.Zero;
        while ((h = FindWindowEx(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero) yield return h;
    }

    public void Dispose()
    {
        _timer.Stop();
        if (_applied) Restore();
    }

    // ---------- Win32 ----------

    const int AccentDisabled = 0, AccentTransparentGradient = 2, WcaAccentPolicy = 19;

    [StructLayout(LayoutKind.Sequential)]
    struct AccentPolicy { public int State; public int Flags; public uint Color; public int Animation; }

    [StructLayout(LayoutKind.Sequential)]
    struct WindowCompositionAttributeData { public int Attribute; public IntPtr Data; public int Size; }

    static void Apply(IntPtr hwnd, int state, uint color)
    {
        var accent = new AccentPolicy { State = state, Flags = 2, Color = color };
        int size = Marshal.SizeOf<AccentPolicy>();
        var ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(accent, ptr, false);
            var data = new WindowCompositionAttributeData { Attribute = WcaAccentPolicy, Data = ptr, Size = size };
            SetWindowCompositionAttribute(hwnd, ref data);
        }
        finally { Marshal.FreeHGlobal(ptr); }
    }

    [DllImport("user32.dll")] static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string? name);
}
