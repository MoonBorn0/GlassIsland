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
    SidebarWindow? _sidebar;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Beklenmeyen bir hata tepsi uygulamasını sessizce kapatmasın.
        DispatcherUnhandledException += (_, args) => args.Handled = true;
        _single = new Mutex(true, @"Local\GlassIsland.SingleInstance", out bool first);
        if (!first) { Shutdown(); return; }

        var settings = AppSettings.Load(AppSettings.DefaultPath);
        _window = new IslandWindow(settings);
        _sidebar = new SidebarWindow(_window.Machine, settings);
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
            _sidebar.ApplySettings(s);
        }
        _window.SettingsChanged += Apply;
        _sidebar.SettingsChanged += Apply;
        _window.Show();
        _sidebar.Show();
        _tray = new TrayIcon(settings, Apply, () => Shutdown());
        StartServices(settings);
    }

    partial void StartServicesCore(AppSettings settings, IslandWindow window, SidebarWindow sidebar);
    void StartServices(AppSettings settings) => StartServicesCore(settings, _window!, _sidebar!);
    partial void StopServices();

    protected override void OnExit(ExitEventArgs e)
    {
        StopServices();
        _tray?.Dispose();
        _single?.Dispose();
        base.OnExit(e);
    }
}
