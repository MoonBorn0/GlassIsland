using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows.Media;
using GlassIsland.App.Native;
using GlassIsland.Core;

namespace GlassIsland.App.Launcher;

public sealed class LauncherBackend : ILauncherBackend
{
    static readonly string[][] Defaults =
    [
        ["File Explorer", "Dosya Gezgini", "Microsoft.Windows.Explorer"],
        ["Google Chrome", "Chrome", "Microsoft Edge", "MSEdge"],
        ["Spotify", "Spotify Music"],
        ["Visual Studio Code", "Microsoft Visual Studio Code"],
        ["Terminal", "Windows Terminal"],
        ["Settings", "Ayarlar", "windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel"]
    ];

    readonly LaunchHistory _history = new();
    readonly Dictionary<string, ImageSource?> _icons = new();
    Dictionary<string, OpenWindow> _windows = new();
    volatile LauncherItem[] _apps = [];
    readonly object _scanLock = new();
    bool _scanning;
    long _nextScan;

    public LauncherBackend() => RefreshCatalog();

    internal IReadOnlyList<LauncherItem> Applications => _apps;

    void RefreshCatalog()
    {
        lock (_scanLock)
        {
            if (_scanning || Environment.TickCount64 < _nextScan) return;
            _scanning = true;
        }

        var worker = new Thread(() =>
        {
            try
            {
                _apps = AppCatalog.Scan();
                lock (_scanLock) _nextScan = Environment.TickCount64 + 600_000;
            }
            catch (Exception ex) { Debug.WriteLine(ex); } // Son başarılı listeyi koru.
            finally { lock (_scanLock) _scanning = false; }
        }) { IsBackground = true, Name = "GlassIsland.AppsFolder" };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
    }

    public void Refresh()
    {
        RefreshCatalog();
        var current = OpenWindow.Scan();
        foreach (var window in _windows.Values)
            if (!current.TryGetValue(window.Item.Id, out var next) || next.ProcessId != window.ProcessId)
                _icons.Remove(window.Item.Id);
        _windows = current;
    }

    public IReadOnlyList<LauncherItem> Search(string query, int max = 8) =>
        LauncherSearch.Rank(_apps.Concat(_windows.Values.Select(w => w.Item)), query, _history.Counts, max);

    public IReadOnlyList<LauncherItem> Pinned(int count)
    {
        if (count <= 0) return [];
        var apps = _apps;
        var byId = apps.ToDictionary(a => a.Id, StringComparer.OrdinalIgnoreCase);
        var result = new List<LauncherItem>();
        foreach (var id in _history.Top(_history.Counts.Count))
        {
            if (byId.Remove(id, out var app)) result.Add(app);
            if (result.Count == count) return result;
        }

        foreach (var names in Defaults)
        {
            var app = names.SelectMany(name => apps.Where(a =>
                name.Equals(a.Name, StringComparison.OrdinalIgnoreCase) ||
                name.Equals(a.Id, StringComparison.OrdinalIgnoreCase))).FirstOrDefault();
            if (app != null && !_history.Hidden.Contains(app.Id) && byId.Remove(app.Id)) result.Add(app);
            if (result.Count == count) break;
        }
        return result;
    }

    public void RemovePinned(LauncherItem item) => _history.Remove(item.Id);

    public ImageSource? Icon(LauncherItem item)
    {
        if (_icons.TryGetValue(item.Id, out var cached)) return cached;
        var path = item.Kind == LauncherItemKind.App
            ? @"shell:AppsFolder\" + item.Id
            : _windows.GetValueOrDefault(item.Id)?.Exe;
        return path == null ? null : _icons[item.Id] = ShellIcon.Load(path);
    }

    public void Activate(LauncherItem item)
    {
        if (item.Kind == LauncherItemKind.Window)
        {
            if (_windows.TryGetValue(item.Id, out var window) &&
                Win32.GetWindowThreadProcessId(window.Handle, out uint pid) != 0 && pid == window.ProcessId)
                Win32.FocusWindow(window.Handle);
            return;
        }

        try
        {
            var start = new ProcessStartInfo("explorer.exe") { UseShellExecute = true, ErrorDialog = false };
            start.ArgumentList.Add(@"shell:AppsFolder\" + item.Id);
            using var process = Process.Start(start);
            _history.Record(item.Id);
        }
        catch (System.ComponentModel.Win32Exception ex) { Debug.WriteLine(ex); }
    }
}
