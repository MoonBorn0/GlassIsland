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
    LauncherWindow? _launcher;
    DockWindow? _dock;
    Dock.DockBackend? _dockBackend;
    Services.TaskbarTintService? _taskbarTint;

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
        _launcher = new LauncherWindow(_window, settings, new Launcher.LauncherBackend());
        _dockBackend = new Dock.DockBackend();
        _dock = new DockWindow(settings, _dockBackend);
        _taskbarTint = new Services.TaskbarTintService(settings, Dispatcher);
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
            _launcher.ApplySettings(s);
            _dock.ApplySettings(s);
            _dockBackend.ApplySettings(s);
            _taskbarTint.ApplySettings(s);
        }
        _sidebar.SettingsChanged += Apply;
        _window.Show();
        _sidebar.Show();
        _dock.Show();
        _taskbarTint.Start();
        _tray = new TrayIcon(settings, Apply, () => Shutdown(), _launcher.Toggle);
        StartServices(settings);
    }

    partial void StartServicesCore(AppSettings settings, IslandWindow window, SidebarWindow sidebar, LauncherWindow launcher, DockWindow dock);
    void StartServices(AppSettings settings) => StartServicesCore(settings, _window!, _sidebar!, _launcher!, _dock!);
    partial void StopServices();

    protected override void OnExit(ExitEventArgs e)
    {
        StopServices();
        _taskbarTint?.Dispose();
        _dockBackend?.Dispose();
        _tray?.Dispose();
        _single?.Dispose();
        base.OnExit(e);
    }
}
