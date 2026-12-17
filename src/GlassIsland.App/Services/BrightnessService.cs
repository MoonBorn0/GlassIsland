using System;
using System.Management;
using GlassIsland.Core;

namespace GlassIsland.App.Services;

/// <summary>Dizüstü ekran parlaklığı değişince adada çubuk gösterir (harici monitörlerde çalışmaz).</summary>
internal sealed class BrightnessService : IDisposable
{
    readonly IslandWindow _window;
    ManagementEventWatcher? _watcher;

    public BrightnessService(IslandWindow window) => _window = window;

    public void Start()
    {
        try
        {
            _watcher = new ManagementEventWatcher(new ManagementScope(@"root\WMI"),
                new EventQuery("SELECT * FROM WmiMonitorBrightnessEvent"));
            _watcher.EventArrived += (_, e) =>
            {
                if (e.NewEvent.Properties["Brightness"]?.Value is not byte level) return;
                _window.Dispatcher.BeginInvoke(() =>
                {
                    _window.Machine.ShowLevel(LevelKind.Brightness, level / 100.0, DateTime.UtcNow);
                    _window.Refresh();
                });
            };
            _watcher.Start();
        }
        catch { _watcher?.Dispose(); _watcher = null; }
    }

    public void Dispose()
    {
        try { _watcher?.Stop(); } catch { }
        _watcher?.Dispose();
    }
}
