using System;
using System.IO;
using System.Threading;
using System.Windows;
using GlassIsland.Core;

namespace GlassIsland.App;

public partial class App : System.Windows.Application
{
    const int RestartNoPatch = 4, RestartNoReboot = 8;
    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int RegisterApplicationRestart(string? commandLine, int flags);

    Mutex? _single;
    TrayIcon? _tray;
    IslandWindow? _window;
    LauncherWindow? _launcher;
    DockWindow? _dock;
    SettingsWindow? _settingsWindow;
    Side.SideHandle? _side;
    Dock.StartPanel? _start;
    Launcher.StartKeyService? _startKey;
    Dock.DockDisplays? _displays;
    Dock.DockBackend? _dockBackend;
    Dock.OdaWindow? _odaWindow;
    OdaState _odaState = new(false, 0);
    readonly System.Windows.Threading.DispatcherTimer _badgeTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    Services.TaskbarTintService? _taskbarTint;
    Services.DndAudioMute? _dndMute;
    SideStore? _sideStore;
    SideStore SideData => _sideStore ??= new SideStore(SideStore.DefaultPath);

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args is ["--taskbar-guard", var id, var token])
        {
            Dock.TaskbarGuard.Watch(id, token);
            Shutdown();
            return;
        }
        // Beklenmeyen bir hata tepsi uygulamasını sessizce kapatmasın.
        DispatcherUnhandledException += (_, args) => args.Handled = true;
        _single = new Mutex(true, @"Local\GlassIsland.SingleInstance", out bool first);
        if (!first) { Shutdown(); return; }
        // Yakalanamayan bir çökme (ör. WinRT bellek hatası) veya donmada Windows uygulamayı yeniden açsın.
        // Güncelleme ve yeniden başlatmada değil: açılışta zaten Run kaydı başlatıyor.
        RegisterApplicationRestart(null, RestartNoPatch | RestartNoReboot);

        var settings = AppSettings.Load(AppSettings.DefaultPath);
        if (settings.HookKey == "")
        {
            settings.HookKey = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
            try { settings.Save(AppSettings.DefaultPath); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        Lang.Use(settings.Language);
        JumpMenu.ApplyTheme(settings);
        _window = new IslandWindow(settings);
        _window.VideoResized += () => { try { settings.Save(AppSettings.DefaultPath); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } };
        var workspaces = new Services.WorkspaceService();
        var catalog = new Launcher.LauncherBackend(settings, workspaces);
        _launcher = new LauncherWindow(_window, settings, catalog);
        _dockBackend = new Dock.DockBackend();
        _dock = new DockWindow(settings, _dockBackend);
        _taskbarTint = new Services.TaskbarTintService(settings, Dispatcher);
        _dndMute = new Services.DndAudioMute();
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
            Lang.Use(s.Language);
            _odaWindow?.ApplyLanguage();
            JumpMenu.ApplyTheme(s);
            _window.ApplySettings(s);
            _launcher.ApplySettings(s);
            _dock.ApplySettings(s);
            if (!s.UsesDock(BarItems.Oda))
            {
                _odaWindow?.ShutdownWindow();
                _odaWindow = null;
                _odaState = new OdaState(false, 0);
                _dock.SetOdaState(_odaState);
                _displays?.SetOdaState(_odaState);
            }
            // Tepsi sunucusu açıkken görev çubuğu mesajları bize gelir: Windows çubuğunun otomatik gizleme
            // durumu, sunucu durdurulduktan sonra geri alınsın, başlatılmadan önce ayarlansın.
            bool tray = HostsTray(s);
            if (!tray) Dock.TrayHost.Apply(false);
            _dockBackend.ApplySettings(s);
            _startKey?.Enable(s.Dock && s.ReplaceTaskbar);
            if (tray) Dock.TrayHost.Apply(true);
            if (!s.Dock) _start?.Close();
            else _start?.ApplySettings(s);
            Dock.DockFlyout.ApplySettings(s);
            _displays?.Apply(s);
            _taskbarTint.ApplySettings(s);
            ApplySnipHotkey(s.SnipHotkey);
            SyncServices(s);
            SyncBadges(s);
            _settingsWindow?.Reload();
        }
        void OpenSettings() => OpenSettingsAt(SettingsWindow.SettingsPage.General);
        void OpenSettingsAt(SettingsWindow.SettingsPage page)
        {
            if (_settingsWindow == null)
            {
                _settingsWindow = new SettingsWindow(settings, Apply, workspaces);
                _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            }
            _settingsWindow.ShowPage(page);
        }
        catalog.Commands =
        [
            new("Ekran görüntüsü al", "\uE7A8", "Alan seç, kopyala ya da rafa at", () => StartSnip(Capture.SnipMode.Choose)),
            new("Ekrandaki yazıyı kopyala", "\uE8D2", "Alan seç, içindeki yazı panoya gelsin", () => StartSnip(Capture.SnipMode.Text)),
            new("GlassIsland ayarları", "\uE713", "Ada, dock, başlatıcı ve düzenler", OpenSettings),
            new("Barları kişiselleştir", "\uE70F", "Ada, dock ve kenar çubuğuna parça ekle ya da çıkar", () => OpenSettingsAt(SettingsWindow.SettingsPage.Customize)),
        ];
        Dock.DockFlyout.SettingsChanged += Apply;
        // Kapalı ada hiç gösterilmez; pencere yalnızca hatırlatma çıkarsa görünür.
        if (settings.Island) _window.Show();
        else new System.Windows.Interop.WindowInteropHelper(_window).EnsureHandle();
        _dock.Show();
        _taskbarTint.Start();
        _tray = new TrayIcon(settings, Apply, () => Shutdown(), _launcher.Toggle, OpenSettings);
        _dock.SettingsMenuRequested += _tray.ShowMenu;
        _dock.SearchRequested += _launcher.Toggle;
        void OpenOda(FrameworkElement anchor)
        {
            if (!settings.UsesDock(BarItems.Oda)) return;
            if (_odaWindow is null)
            {
                string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GlassIsland", "Oda");
                var window = _odaWindow = new Dock.OdaWindow(OdaLink.Site, folder);
                window.StateChanged += state =>
                {
                    if (_odaWindow != window) return;
                    _odaState = state;
                    _dock.SetOdaState(state);
                    _displays?.SetOdaState(state);
                };
            }
            _odaWindow.Toggle(anchor);
        }
        _dock.OdaRequested += OpenOda;
        FrameworkElement? startAnchor = null;
        Action<FrameworkElement> openStart = anchor =>
        {
            if (_start is { IsVisible: true, Leaving: false })
            {
                bool same = anchor == startAnchor;
                _start.Close();
                if (same) return;
            }
            var panel = new Dock.StartPanel(catalog, settings, OpenSettings);
            panel.Closed += (_, _) =>
            {
                if (_start == panel) { _start = null; startAnchor = null; }
            };
            startAnchor = anchor;
            _start = panel;
            panel.Open(anchor);
        };
        _dock.StartRequested += openStart;
        _startKey = new Launcher.StartKeyService(Dispatcher, () =>
        {
            if (settings.Dock && settings.ReplaceTaskbar)
                openStart(_displays?.StartAtCursor() ?? _dock.StartAnchor);
        });
        _startKey.Enable(settings.Dock && settings.ReplaceTaskbar);
        StartServices(settings);
        // Dock (ve Windows çubuğunun otomatik gizlemesi) StartServices içinde kuruldu; tepsiyi şimdi devral.
        Dock.TrayHost.Apply(HostsTray(settings));
        _dock.SecondaryDisplays = _displays = new Dock.DockDisplays(
            settings, _dockBackend, _tray.ShowMenu, _launcher.Toggle, openStart, OpenOda);
        _dock.SetOdaState(_odaState);
        _displays.SetOdaState(_odaState);
        var badges = new Dock.AiBadges();
        void UpdateBadges()
        {
            if (!_badgeTimer.IsEnabled || !_dockBackend.Enabled) return;
            var now = DateTime.UtcNow;
            var states = badges.Update(_window.Machine.AiStatuses(now), _dockBackend.Items(0), now);
            _dock.SetAiStatuses(states);
            _displays.SetAiStatuses(states);
        }
        _badgeTimer.Tick += (_, _) => UpdateBadges();
        _dockBackend.Changed += UpdateBadges;
        SyncBadges(settings);
        // Açılışta büyük konuşma kayıtları okunur; o sırada alınan yüzlerce MB bellek kendiliğinden geri verilmiyor.
        _ = System.Threading.Tasks.Task.Delay(TimeSpan.FromSeconds(20)).ContinueWith(_ => GC.Collect(2, GCCollectionMode.Aggressive, true, true));
    }

    void SyncBadges(AppSettings settings)
    {
        bool on = settings.UsesDock(BarItems.Badges);
        if (on == _badgeTimer.IsEnabled) return;
        _badgeTimer.IsEnabled = on;
        if (on) return;
        var none = new System.Collections.Generic.Dictionary<string, AiState>();
        _dock?.SetAiStatuses(none);
        _displays?.SetAiStatuses(none);
    }

    static bool HostsTray(AppSettings s) => s.ReplaceTaskbar && s.UsesDock(BarItems.Tray);

    partial void StartServicesCore(AppSettings settings, IslandWindow window, LauncherWindow launcher, DockWindow dock);
    void StartServices(AppSettings settings) => StartServicesCore(settings, _window!, _launcher!, _dock!);
    partial void StopServices();

    protected override void OnExit(ExitEventArgs e)
    {
        _badgeTimer.Stop();
        _startKey?.Dispose();
        Dock.TrayHost.Stop();
        StopServices();
        _odaWindow?.ShutdownWindow();
        _odaWindow = null;
        _displays?.Dispose();
        _taskbarTint?.Dispose();
        _dndMute?.Dispose();
        _dockBackend?.Dispose();
        _tray?.Dispose();
        _single?.Dispose();
        base.OnExit(e);
    }
}
