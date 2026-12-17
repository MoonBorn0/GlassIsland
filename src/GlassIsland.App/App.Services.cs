using System;
using System.Collections.Generic;
using GlassIsland.App.Native;
using GlassIsland.App.Services;
using GlassIsland.Core;

namespace GlassIsland.App;

public partial class App
{
    readonly List<IDisposable> _services = new();

    partial void StartServicesCore(AppSettings settings, IslandWindow window, SidebarWindow sidebar, LauncherWindow launcher)
    {
        var hider = new NativeOsdHider(window.Dispatcher);
        var media = new MediaService(window);
        var volume = new VolumeService(window, () => { if (settings.HideNativeOsd) hider.HideSoon(); });
        var brightness = new BrightnessService(window);
        var battery = new BatteryService(window);
        var claude = new ClaudeWatcher(window);
        var cli = new CliWatcher(window);
        var server = new StatusServer(window, claude);
        var usage = new UsageService(window);
        var stats = new SystemStatsService(window);
        var claudeLimits = new ClaudeLimitsService(window);
        var fullscreen = new FullscreenWatcher(sidebar);
        _services.AddRange(new IDisposable[] { media, volume, brightness, battery, claude, cli, server, usage, stats, claudeLimits, fullscreen });
        window.AiActivated += status =>
        {
            if (status.Source != "Claude") return;
            var target = claude.FocusWindow;
            if (!Win32.IsWindow(target)) return;
            if (Win32.IsIconic(target)) Win32.ShowWindow(target, Win32.SW_RESTORE);
            // Ada odak almadığından ön plandaki pencerenin giriş kuyruğuna geçici olarak bağlan.
            var current = Win32.GetCurrentThreadId();
            var foreground = Win32.GetWindowThreadProcessId(Win32.GetForegroundWindow(), 0);
            bool attached = foreground != 0 && current != foreground && Win32.AttachThreadInput(current, foreground, true);
            try { Win32.SetForegroundWindow(target); }
            finally { if (attached) Win32.AttachThreadInput(current, foreground, false); }
        };

        media.Start();
        volume.Start();
        brightness.Start();
        battery.Start();
        claude.Start();
        cli.Start();
        server.Start();
        usage.Start();
        stats.Start();
        claudeLimits.Start();
        fullscreen.Start();
    }

    partial void StopServices()
    {
        foreach (var s in _services)
        {
            try { s.Dispose(); } catch { }
        }
        _services.Clear();
    }
}
