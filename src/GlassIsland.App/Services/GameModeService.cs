using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Threading;
using GlassIsland.App.Dock;
using GlassIsland.App.Native;
using GlassIsland.Core;
using Microsoft.Win32;

namespace GlassIsland.App.Services;

/// <summary>Oyun öndeyken adayı gizler, Rahatsız Etmeyin'i açar; oyun bitince ikisini de geri alır.</summary>
internal sealed class GameModeService : IDisposable
{
    readonly IslandWindow _window;
    readonly AppSettings _settings;
    readonly DispatcherTimer _timer;
    readonly GameSession _session = new();
    HashSet<string> _known = new(StringComparer.OrdinalIgnoreCase);
    DateTime _knownAt;
    uint _game;
    (nint Window, uint Process, string? Exe) _last;

    public GameModeService(IslandWindow window, AppSettings settings)
    {
        _window = window;
        _settings = settings;
        _timer = new DispatcherTimer(DispatcherPriority.Background, window.Dispatcher) { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += (_, _) => Update();
    }

    public void Start()
    {
        RestoreDnd(); // önceki çalışma oyun sırasında kapanmış olabilir
        _timer.Start();
    }

    void Update()
    {
        uint process = 0;
        bool front = _settings.GameMode && GameInFront(out process);
        _window.SetGaming(front);
        if (front) _game = process;
        // Ayar kapatıldıysa oturum beklemeden biter.
        switch (_session.Update(front, _settings.GameMode && DockInventory.ImagePath(_game) != null, DateTime.UtcNow))
        {
            case GameChange.Started when !(WindowsFocusAssist.TryGetEnabled() ?? _settings.DoNotDisturb):
                _settings.GameModeDnd = true;
                DockFlyout.SetDoNotDisturb(true);
                break;
            case GameChange.Ended:
                RestoreDnd();
                break;
        }
    }

    /// <summary>Yalnızca oyun modunun açtığı Rahatsız Etmeyin kapatılır.</summary>
    void RestoreDnd()
    {
        if (!_settings.GameModeDnd) return;
        _settings.GameModeDnd = false;
        DockFlyout.SetDoNotDisturb(false);
    }

    bool GameInFront(out uint process)
    {
        process = 0;
        var hwnd = Win32.GetForegroundWindow();
        if (hwnd == 0 || Win32.GetWindowThreadProcessId(hwnd, out process) == 0 || process == Environment.ProcessId) return false;
        bool exclusive = Win32.SHQueryUserNotificationState(out int state) == 0 && state == 3;
        if (!exclusive && !FullscreenWatcher.IsFullscreen(Win32.MonitorFromWindow(hwnd, 2))) return false;
        if (_last.Window != hwnd || _last.Process != process) _last = (hwnd, process, DockInventory.ImagePath(process));
        if (DateTime.UtcNow - _knownAt > TimeSpan.FromMinutes(1)) ReadKnownGames();
        return GameDetector.IsGame(_last.Exe, _known, exclusive);
    }

    // Windows'un oyun saydığı uygulamalar (Game Bar): yeni oyun ilk açılışta eklenir.
    void ReadKnownGames()
    {
        _knownAt = DateTime.UtcNow;
        try
        {
            using var games = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children");
            if (games == null) return;
            var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in games.GetSubKeyNames())
            {
                using var game = games.OpenSubKey(name);
                if (game?.GetValue("MatchedExeFullPath") is string { Length: > 0 } exe) known.Add(exe);
            }
            _known = known;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
    }

    public void Dispose()
    {
        _timer.Stop();
        if (!_settings.GameModeDnd) return;
        // Uygulama kapanıyor: ayarı pencerelere yeniden uygulamadan yalnızca Windows'u ve dosyayı düzelt.
        WindowsFocusAssist.TrySetEnabled(false);
        _settings.GameModeDnd = _settings.DoNotDisturb = false;
        try { _settings.Save(AppSettings.DefaultPath); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
