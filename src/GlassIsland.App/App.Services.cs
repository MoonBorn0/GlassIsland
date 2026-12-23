using System;
using System.Collections.Generic;
using GlassIsland.App.Native;
using GlassIsland.App.Services;
using GlassIsland.Core;

namespace GlassIsland.App;

public partial class App
{
    readonly List<IDisposable> _services = new();

    partial void StartServicesCore(AppSettings settings, IslandWindow window, LauncherWindow launcher, DockWindow dock)
    {
        Dock.DockFlyout.GetSettings = () => settings;
        _dockBackend!.Start(dock, settings);
        var hider = new NativeOsdHider(window.Dispatcher);
        var media = new MediaService(window);
        var volume = new VolumeService(window, () => { if (settings.HideNativeOsd) hider.HideSoon(); });
        var brightness = new BrightnessService(window);
        var battery = new BatteryService(window);
        var claude = new ClaudeWatcher(window);
        var cli = new CliWatcher(window);
        var server = new StatusServer(window, claude, settings);
        var usage = new UsageService(window);
        var stats = new SystemStatsService(window, settings);
        var claudeLimits = new ClaudeLimitsService(window);
        var agyLimits = new AgyLimitsService(window);
        var fullscreen = new FullscreenWatcher(window);
        var clipboard = new ClipboardService(window.Clipboard, settings);
        var capture = new CaptureService(window);
        var bluetooth = new BluetoothService(window);
        var update = new UpdateService(window, settings);
        var notifications = new NotificationService(window, settings);
        var game = new GameModeService(window, settings);
        var downloads = new DownloadService(window, settings, DownloadService.Folder());
        var calendar = new CalendarService(CalendarService.DefaultPath);
        var weather = new WeatherService(WeatherService.DefaultPath);
        _side = new Side.SideHandle(window.Shelf, window.Notes, calendar);
        _side.Apply(settings);
        window.CalendarPage.Calendar = calendar;
        window.WorldPage.Weather = weather;
        window.WorldPage.Clocks = new ClockList(ClockList.DefaultPath);
        _services.AddRange(new IDisposable[] { media, volume, brightness, battery, claude, cli, server, usage, stats, claudeLimits, agyLimits, fullscreen, clipboard, capture, bluetooth, update, notifications, calendar, weather, downloads, game, _side });
        window.AiActivated += status =>
        {
            if (status.Source != "Claude") return;
            Win32.FocusWindow(claude.FocusWindow);
        };

        window.SessionActivated += session => Win32.FocusWindow(claude.WindowOf(session.Id));

        window.Machine.Permissions.Changed += () => window.Dispatcher.BeginInvoke(window.Refresh);
        window.PermissionTerminalRequested += request =>
        {
            if (request.Source == "Claude") Win32.FocusWindow(claude.WindowOf(request.SessionId));
        };

        var hotkey = new Launcher.HotkeyService(Launcher.HotkeyService.Space, launcher.Toggle);
        _services.Add(hotkey);
        if (!hotkey.Registered) _tray?.ShowHotkeyConflict();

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
        agyLimits.Start();
        fullscreen.Start();
        clipboard.Start();
        capture.Start();
        bluetooth.Start();
        update.Start();
        notifications.Start();
        calendar.Start();
        downloads.Start();
        game.Start();
        window.SnipRequested += () => StartSnip(Capture.SnipMode.Choose);
        ApplySnipHotkey(settings.SnipHotkey);
    }

    Launcher.HotkeyService? _snipHotkey;

    void ApplySnipHotkey(bool enabled)
    {
        if (enabled == (_snipHotkey != null)) return;
        _snipHotkey?.Dispose();
        _snipHotkey = enabled ? new Launcher.HotkeyService(Launcher.HotkeyService.PrintScreen, () => Capture.Snip.Start(Capture.SnipMode.Choose, _window!.Shelf)) : null;
    }

    /// <summary>GlassIsland'ın kendi penceresinden istenen görüntü: o pencere kapanıp ekrandan silinene kadar kısa bir süre beklenir.</summary>
    async void StartSnip(Capture.SnipMode mode)
    {
        await System.Threading.Tasks.Task.Delay(350);
        Capture.Snip.Start(mode, _window!.Shelf);
    }

    partial void StopServices()
    {
        Dock.DockFlyout.GetSettings = null;
        _snipHotkey?.Dispose();
        foreach (var s in _services)
        {
            try { s.Dispose(); } catch { }
        }
        _services.Clear();
    }
}
