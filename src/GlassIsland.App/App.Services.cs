using System;
using System.Collections.Generic;
using System.Linq;
using GlassIsland.App.Native;
using GlassIsland.App.Services;
using GlassIsland.Core;

namespace GlassIsland.App;

public partial class App
{
    readonly List<IDisposable> _services = new();
    readonly List<ServiceSwitch> _switches = new();
    CalendarService? _calendar;
    ClaudeWatcher? _claude;

    partial void StartServicesCore(AppSettings settings, IslandWindow window, LauncherWindow launcher, DockWindow dock)
    {
        Dock.DockFlyout.GetSettings = () => settings;
        _dockBackend!.Start(dock, settings);
        var hider = new NativeOsdHider(window.Dispatcher);
        var stats = new SystemStatsService(window, settings);
        var update = new UpdateService(window, settings);
        var game = new GameModeService(window, settings);
        window.Calendar = _calendar = new CalendarService(CalendarService.DefaultPath);
        window.Weather = new WeatherService(WeatherService.DefaultPath);
        _services.AddRange(new IDisposable[] { stats, update, game, _calendar, window.Weather });
        window.AiActivated += status =>
        {
            if (status.Source != "Claude") return;
            if (_claude is { } claude) Win32.FocusWindow(claude.FocusWindow);
        };

        window.SessionActivated += session => { if (_claude is { } claude) Win32.FocusWindow(claude.WindowOf(session.Id)); };

        window.Machine.Permissions.Changed += () => window.Dispatcher.BeginInvoke(window.Refresh);
        window.PermissionTerminalRequested += request =>
        {
            if (request.Source == "Claude" && _claude is { } claude) Win32.FocusWindow(claude.WindowOf(request.SessionId));
        };

        var hotkey = new Launcher.HotkeyService(Launcher.HotkeyService.Space, launcher.Toggle);
        _services.Add(hotkey);
        if (!hotkey.Registered) _tray?.ShowHotkeyConflict();

        stats.Start();
        update.Start();
        game.Start();

        // Barlardan çıkarılan parçaların servisleri hiç kurulmaz; ayar değişince SyncServices açar ya da kapatır.
        void When(Func<bool> wanted, Func<IDisposable> start, Action? cleared = null) =>
            _switches.Add(new(wanted, start, cleared == null ? null : () => { cleared(); window.Refresh(); }));

        When(() => settings.Uses(IslandPage.Media), () => { var s = new MediaService(window); s.Start(); return s; },
            () => { window.Machine.SetMedia(null); window.SetSong(null); window.SetArtwork(null); });
        When(() => settings.Uses(IslandPage.Media) && settings.ShowLyrics, () => { var s = new LyricsService(window); s.Start(); return s; });
        When(() => settings.UsesEvent(BarItems.Video) && settings.Uses(IslandPage.Media), () => { var s = new ChromeVideoService(window); s.Start(); return s; }, () => window.SetVideo(null));
        When(() => settings.UsesEvent(BarItems.Level), () =>
        {
            var s = new VolumeService(window, () => { if (settings.HideNativeOsd) hider.HideSoon(); });
            s.Start();
            return s;
        });
        When(() => settings.UsesEvent(BarItems.Level), () => { var s = new BrightnessService(window); s.Start(); return s; });
        When(() => settings.UsesEvent(BarItems.Battery), () => { var s = new BatteryService(window); s.Start(); return s; });
        When(() => settings.UsesEvent(BarItems.Bluetooth), () => { var s = new BluetoothService(window); s.Start(); return s; });
        When(() => settings.UsesEvent(BarItems.Countdown), () => { var s = new CountdownService(window, SideData); s.Start(); return s; },
            () => window.Machine.SetCountdown(null));
        When(() => settings.UsesEvent(BarItems.Capture), () => { var s = new CaptureService(window); s.Start(); return s; },
            () => window.Machine.SetCapture(CaptureUse.None));
        When(settings.UsesAi, () => { _claude = new ClaudeWatcher(window); _claude.Start(); return _claude; },
            () => { _claude = null; window.Machine.ClearAi(); });
        When(settings.UsesAi, () => { var s = new CliWatcher(window); s.Start(); return s; });
        When(settings.UsesAi, () => { var s = new StatusServer(window, _claude!, settings); s.Start(); return s; });
        When(() => settings.Uses(IslandPage.Ai), () => { var s = new UsageService(window); s.Start(); return s; });
        When(() => settings.Uses(IslandPage.Ai), () => { var s = new ClaudeLimitsService(window); s.Start(); return s; });
        When(() => settings.Uses(IslandPage.Ai), () => { var s = new AgyLimitsService(window); s.Start(); return s; });
        When(settings.UsesClipboard, () => { var s = new ClipboardService(window.Clipboard, settings); s.Start(); return s; });
        When(() => settings.Island && settings.ShowDownloads, () =>
        {
            var s = new DownloadService(window, settings, DownloadService.Folder());
            s.Start();
            return s;
        }, () => window.Machine.SetDownload(null, DateTime.UtcNow));
        When(() => settings.Island && settings.IslandNotifications, () => { var s = new NotificationService(window, settings); s.Start(); return s; });
        When(() => settings.Island, () => { var s = new FullscreenWatcher(window); s.Start(); return s; });
        When(settings.UsesSide, () => _side = new Side.SideHandle(window.Shelf, window.Notes, _calendar, SideData), () => _side = null);
        When(() => settings.TouchEdges, () => { var s = new TouchEdgeService(window, settings); s.Start(); return s; });
        SyncServices(settings);
        window.SnipRequested += () => StartSnip(Capture.SnipMode.Choose);
        ApplySnipHotkey(settings.SnipHotkey);
    }

    void SyncServices(AppSettings settings)
    {
        foreach (var service in _switches) service.Sync();
        if (settings.UsesCalendar()) _calendar?.Start();
        else _calendar?.Stop();
        _side?.Apply(settings);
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
        foreach (var s in _switches.Concat<IDisposable>(_services))
        {
            try { s.Dispose(); } catch { }
        }
        _switches.Clear();
        _services.Clear();
    }
}
