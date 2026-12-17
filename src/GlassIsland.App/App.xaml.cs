using System;
using System.IO;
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
        bool startup = settings.StartWithWindows;
        void Apply(AppSettings s)
        {
            if (startup != s.StartWithWindows)
            {
                startup = s.StartWithWindows;
                TrayIcon.SetStartup(startup);
            }
            try { s.Save(AppSettings.DefaultPath); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Dosya yazılamasa da ayarlar bu oturumda geçerli.
            }
            _window.ApplySettings(s);
        }
        _window.SettingsChanged += Apply;
        _window.Show();
        _tray = new TrayIcon(settings, Apply, () => Shutdown());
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
