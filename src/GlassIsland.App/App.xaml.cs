using System;
using System.Threading;
using System.Windows;
using GlassIsland.Core;

namespace GlassIsland.App;

public partial class App : System.Windows.Application
{
    Mutex? _single;
    TrayIcon? _tray;
    IslandWindow? _window;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Beklenmeyen bir hata tepsi uygulamasını sessizce kapatmasın.
        DispatcherUnhandledException += (_, args) => args.Handled = true;
        _single = new Mutex(true, @"Local\GlassIsland.SingleInstance", out bool first);
        if (!first) { Shutdown(); return; }

        var settings = AppSettings.Load(AppSettings.DefaultPath);
        _window = new IslandWindow(settings);
        _window.Show();
        _tray = new TrayIcon(settings, s => _window.ApplySettings(s), () => Shutdown());
        StartServices(settings);
    }

    partial void StartServicesCore(AppSettings settings, IslandWindow window);
    void StartServices(AppSettings settings) => StartServicesCore(settings, _window!);
    partial void StopServices();

    protected override void OnExit(ExitEventArgs e)
    {
        StopServices();
        _tray?.Dispose();
        _single?.Dispose();
        base.OnExit(e);
    }
}
