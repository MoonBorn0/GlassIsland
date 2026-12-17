using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Media;
using System.Windows.Threading;
using GlassIsland.App.Launcher;
using GlassIsland.App.Native;
using GlassIsland.Core;
using NAudio.CoreAudioApi;

namespace GlassIsland.App.Dock;

public sealed class DockBackend : IDockBackend, IDisposable
{
    readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    readonly WinEventProc _callback;
    readonly List<nint> _hooks = new();
    FileSystemWatcher? _watcher;
    DockBar? _bar;
    DockApp[] _pins = [];
    DockGroup[] _groups = [];
    DockItem[] _items = [];
    Dictionary<string, ImageSource?> _icons = new();
    bool _enabled, _busy, _pending, _reloadPins;
    DockStatus? _status;
    long _statusTime;

    public DockBackend()
    {
        _callback = OnWindowEvent;
        _timer.Tick += (_, _) => { _timer.Stop(); Refresh(); };
    }

    internal void Start(DockWindow dock, AppSettings settings)
    {
        _bar = new DockBar(dock);
        ApplySettings(settings);
    }

    public void ApplySettings(AppSettings settings)
    {
        _bar?.Apply(settings.Dock);
        if (_enabled == settings.Dock) return;
        _enabled = settings.Dock;
        if (!_enabled)
        {
            StopWatching();
            return;
        }

        Hook(3, 3); // EVENT_SYSTEM_FOREGROUND
        Hook(0x16, 0x17); // MINIMIZESTART/END
        Hook(0x8000, 0x8003); // CREATE, DESTROY, SHOW, HIDE
        Hook(0x800C, 0x800C); // NAMECHANGE
        WatchPins();
        _reloadPins = true;
        Refresh();
    }

    void Hook(uint first, uint last)
    {
        var hook = SetWinEventHook(first, last, 0, _callback, 0, 0, 2 /* OUTOFCONTEXT | SKIPOWNPROCESS */);
        if (hook != 0) _hooks.Add(hook);
    }

    void OnWindowEvent(nint hook, uint kind, nint hwnd, int obj, int child, uint thread, uint time)
    {
        if (hwnd == 0 || obj != 0 || child != 0) return;
        // A destroyed HWND may no longer have an ancestor. Only tracked
        // top-level windows can disappear from the current snapshot.
        if (kind == 0x8001)
        {
            if (!_busy && !Array.Exists(_groups, g => g.Windows.Contains(hwnd))) return;
        }
        else if (kind >= 0x8000 && GetAncestor(hwnd, 2 /* GA_ROOT */) != hwnd) return;
        Schedule();
    }

    void WatchPins()
    {
        try
        {
            _watcher = new FileSystemWatcher(DockInventory.Folder, "*.lnk");
            _watcher.Created += PinsChanged;
            _watcher.Deleted += PinsChanged;
            _watcher.Renamed += PinsChanged;
            _watcher.Changed += PinsChanged;
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { }
    }

    void PinsChanged(object sender, FileSystemEventArgs args) =>
        _dispatcher.BeginInvoke(() => { _reloadPins = true; Schedule(); });

    void Schedule()
    {
        // Coalesce events without starving updates during a continuous title change.
        if (_enabled && !_timer.IsEnabled) _timer.Start();
    }

    async void Refresh()
    {
        if (!_enabled) return;
        if (_busy) { _pending = true; return; }
        _busy = true;
        bool reload = _reloadPins;
        _reloadPins = false;
        var previous = _items.Select(i => i.Id).ToArray();
        var cache = _icons;
        try
        {
            var result = await Task.Run(() =>
            {
                var pins = reload ? DockInventory.Pins() : _pins;
                var groups = DockInventory.Scan(pins, previous);
                var icons = groups.ToDictionary(g => g.App.Id, g =>
                    (!reload || g.App.Shortcut == null) && cache.TryGetValue(g.App.Id, out var icon)
                        ? icon : LoadIcon(g.App));
                return (pins, groups, icons);
            });
            if (!_enabled) return;
            (_pins, _groups, _icons) = result;
            var active = Foreground();
            var items = _groups.Select(g => new DockItem(g.App.Id, g.App.Name, g.App.Shortcut != null,
                g.Windows.Count != 0, g.Windows.Contains(active), g.Windows.Count)).ToArray();
            if (!_items.SequenceEqual(items))
            {
                _items = items;
                Changed?.Invoke();
            }
        }
        finally
        {
            _busy = false;
            if (_pending) { _pending = false; Schedule(); }
        }
    }

    static ImageSource? LoadIcon(DockApp app)
    {
        if (app.AppId != null && ShellIcon.Load(@"shell:AppsFolder\" + app.AppId) is { } image) return image;
        return (app.Shortcut == null ? null : ShellIcon.Load(app.Shortcut))
            ?? (app.Exe == null ? null : ShellIcon.Load(app.Exe));
    }

    public event Action? Changed;
    public IReadOnlyList<DockItem> Items() => _items;
    public ImageSource? Icon(DockItem item) => _icons.GetValueOrDefault(item.Id);
    DockGroup? Find(DockItem item) => Array.Find(_groups, g => g.App.Id == item.Id);

    static nint Foreground()
    {
        var hwnd = Win32.GetForegroundWindow();
        var root = GetAncestor(hwnd, 3 /* GA_ROOTOWNER */);
        return root == 0 ? hwnd : root;
    }

    nint[] _cycle = [];
    nint _lastTarget;

    public void Click(DockItem item)
    {
        if (Find(item) is not { } group) return;
        var windows = group.Windows.Where(Win32.IsWindow).ToArray();
        var active = Foreground();
        // Keep a stable cycle even though focusing a window changes Z-order.
        if (_lastTarget != active || !_cycle.ToHashSet().SetEquals(windows)) _cycle = windows;
        int index = Array.IndexOf(_cycle, active);
        var decision = DockModel.Decide(windows.Length > 0, index >= 0, windows.Length, index);
        switch (decision.Action)
        {
            case DockAction.Launch: Launch(item); break;
            case DockAction.Minimize: ShowWindowAsync(active, 6 /* SW_MINIMIZE */); break;
            default:
                _lastTarget = decision.Action == DockAction.Activate ? windows[0] : _cycle[decision.Index];
                Win32.FocusWindow(_lastTarget);
                break;
        }
    }

    public void Launch(DockItem item)
    {
        if (Find(item)?.App is not { } app) return;
        if (app.Shortcut != null) StartFile(app.Shortcut);
        else if (app.AppId == null || !StartFile(@"shell:AppsFolder\" + app.AppId))
        {
            if (app.Exe != null) StartFile(app.Exe);
        }
    }

    static bool StartFile(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
            return true;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; }
    }

    public void Close(DockItem item)
    {
        if (Find(item) is { } group)
            foreach (var hwnd in group.Windows) PostMessage(hwnd, 0x10 /* WM_CLOSE */, 0, 0);
    }

    public void OpenStart() => Shortcut(0);
    public void OpenSearch() => Shortcut('S');
    public void OpenTray() => Shortcut('B');
    public void OpenQuickSettings() => Shortcut('A');
    public void OpenNotifications() => Shortcut('N');

    static void Shortcut(int key)
    {
        keybd_event(0x5B, 0, 0, 0);
        if (key != 0)
        {
            keybd_event((byte)key, 0, 0, 0);
            keybd_event((byte)key, 0, 2, 0);
        }
        keybd_event(0x5B, 0, 2, 0);
    }

    public DockStatus Status()
    {
        if (_status != null && Environment.TickCount64 - _statusTime < 1000) return _status;
        int volume = 0;
        bool muted = false, up = false, wifi = false;
        try
        {
            using var devices = new MMDeviceEnumerator();
            using var device = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            var endpoint = device.AudioEndpointVolume;
            volume = (int)Math.Round(100 * endpoint.MasterVolumeLevelScalar);
            muted = endpoint.Mute;
        }
        catch (COMException) { }
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                up = true;
                wifi |= nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
            }
        }
        catch (NetworkInformationException) { }
        var power = SystemInformation.PowerStatus;
        var state = power.BatteryChargeStatus;
        var level = power.BatteryLifePercent;
        int? battery = state == BatteryChargeStatus.Unknown || state.HasFlag(BatteryChargeStatus.NoSystemBattery)
            || level is < 0 or > 1 ? null : (int)Math.Round(level * 100);
        _statusTime = Environment.TickCount64;
        return _status = new(volume, muted, up, wifi, battery, // Fişteyken dolu pil "şarj oluyor" bayrağı vermez; fişte olmayı da şarj sayıyoruz.
            battery != null && (state.HasFlag(BatteryChargeStatus.Charging) || power.PowerLineStatus == PowerLineStatus.Online));
    }

    void StopWatching()
    {
        _timer.Stop();
        foreach (var hook in _hooks) UnhookWinEvent(hook);
        _hooks.Clear();
        _watcher?.Dispose();
        _watcher = null;
    }

    public void Dispose()
    {
        _enabled = false;
        _bar?.Dispose();
        StopWatching();
    }

    delegate void WinEventProc(nint hook, uint kind, nint hwnd, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")]
    static extern nint SetWinEventHook(uint first, uint last, nint module, WinEventProc callback, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll")] static extern nint GetAncestor(nint hwnd, uint flags);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(nint hwnd, int command);
    [DllImport("user32.dll")] static extern bool PostMessage(nint hwnd, uint message, nint wParam, nint lParam);
    [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, uint flags, nuint extra);
}
