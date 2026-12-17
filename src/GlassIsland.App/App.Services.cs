using System;
using System.Collections.Generic;
using GlassIsland.App.Services;
using GlassIsland.Core;

namespace GlassIsland.App;

public partial class App
{
    readonly List<IDisposable> _services = new();

    partial void StartServicesCore(AppSettings settings, IslandWindow window)
    {
        var hider = new NativeOsdHider(window.Dispatcher);
        var media = new MediaService(window);
        var volume = new VolumeService(window, () => { if (settings.HideNativeOsd) hider.HideSoon(); });
        var brightness = new BrightnessService(window);
        var battery = new BatteryService(window);
        var claude = new ClaudeWatcher(window);
        var server = new StatusServer(window);
        _services.AddRange(new IDisposable[] { media, volume, brightness, battery, claude, server });

        media.Start();
        volume.Start();
        brightness.Start();
        battery.Start();
        claude.Start();
        server.Start();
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
