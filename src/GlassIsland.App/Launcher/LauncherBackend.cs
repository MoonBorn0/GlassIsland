using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using GlassIsland.App.Native;
using GlassIsland.App.Services;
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

    const string SavePrefix = "düzen ";
    const string SaveId = "save:"; // adsız hâli yalnızca bilgi satırıdır, seçilince bir şey yapmaz

    readonly AppSettings _settings;
    readonly WorkspaceService _workspaces;
    readonly RatesService _rates = new(RatesService.DefaultPath);

    /// <summary>Başlatıcıdan çalıştırılabilen GlassIsland işlemleri.</summary>
    internal IReadOnlyList<LauncherCommand> Commands { get; set; } = [];

    readonly LaunchHistory _history = new();
    readonly Dictionary<string, ImageSource?> _icons = new();
    Dictionary<string, OpenWindow> _windows = new();
    volatile LauncherItem[] _apps = [];
    readonly object _scanLock = new();
    bool _scanning;
    long _nextScan;

    internal LauncherBackend(AppSettings settings, WorkspaceService workspaces)
    {
        _settings = settings;
        _workspaces = workspaces;
        RefreshCatalog();
    }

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

    public IReadOnlyList<LauncherItem> Search(string query, int max = 8)
    {
        if (SaveName(query) is { } name)
            return [new(SaveId + name, $"Şu anki pencereleri “{name}” olarak kaydet", LauncherItemKind.Command,
                _workspaces.List.Find(name) == null ? "Çalışma düzeni" : "Aynı adlı düzenin yerine geçer")];
        if (query.Equals(SavePrefix.Trim(), StringComparison.CurrentCultureIgnoreCase))
            return [new(SaveId, "Düzenin adını yaz", LauncherItemKind.Command, "Örnek: düzen Ders")];
        if (_settings.Currency && _rates.Current == null && QuickAnswers.NeedsRates(query))
            return [new(SaveId, "Kurlar indiriliyor…", LauncherItemKind.Command, "Merkez Bankası'ndan, ilk seferde 10 saniye kadar sürebilir")];
        var found = LauncherSearch.Rank(_apps.Concat(_windows.Values.Select(w => w.Item)).Concat(Workspaces)
            .Concat(Commands.Select(c => new LauncherItem(c.Name, c.Name, LauncherItemKind.Command, c.Detail))), query, _history.Counts, max);
        return Answer(query) is { } answer ? LauncherSearch.Combine(found, [answer], max) : found;
    }

    /// <summary>"düzen Ders" → "Ders".</summary>
    static string? SaveName(string query) =>
        query.StartsWith(SavePrefix, StringComparison.CurrentCultureIgnoreCase) && query[SavePrefix.Length..].Trim() is { Length: > 0 } name ? name : null;

    LauncherItem? Answer(string query) =>
        QuickAnswers.For(query, _settings.Currency ? _rates.Current : null) is { } answer
            ? new(answer.Copy, answer.Text, LauncherItemKind.Answer, answer.Detail) : null;

    public async Task<IReadOnlyList<LauncherItem>> SearchMoreAsync(string query, int max = 8)
    {
        if (SaveName(query) != null || query.Equals(SavePrefix.Trim(), StringComparison.CurrentCultureIgnoreCase)) return [];
        if (QuickAnswers.NeedsRates(query))
        {
            if (!_settings.Currency) return [];
            await _rates.RefreshAsync();
            if (Answer(query) is { } answer) return [answer];
            return _rates.Current == null ? [new(SaveId, "Kurlar indirilemedi", LauncherItemKind.Command, "Bir dakika sonra yeniden dene")] : [];
        }
        return _settings.FileSearch && Answer(query) == null ? await FileIndex.SearchAsync(query, max) : [];
    }

    public IReadOnlyList<LauncherItem> Workspaces => _workspaces.List.Items
        .Select(w => new LauncherItem(w.Name, w.Name, LauncherItemKind.Workspace,
            string.Join(" · ", w.Windows.Select(x => x.Name).Distinct()))).ToArray();

    public bool StaysOpen(LauncherItem item) => item.Kind == LauncherItemKind.Command && item.Id.StartsWith(SaveId, StringComparison.Ordinal);

    public string Glyph(LauncherItem item) => item.Kind switch
    {
        LauncherItemKind.Window => "\uE7C4",
        LauncherItemKind.Workspace => "\uE737",
        LauncherItemKind.Command => Commands.FirstOrDefault(c => c.Name == item.Id)?.Glyph ?? "\uE74E",
        LauncherItemKind.File => "\uE8A5",
        LauncherItemKind.Answer => "\uE8EF",
        _ => "\uE71D",
    };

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
        var path = item.Kind switch
        {
            LauncherItemKind.App => @"shell:AppsFolder\" + item.Id,
            LauncherItemKind.Window => _windows.GetValueOrDefault(item.Id)?.Exe,
            LauncherItemKind.File => item.Id,
            _ => null,
        };
        // Dosya simgeleri önbelleğe girmez: aranan her dosya bellekte kalmasın.
        if (item.Kind == LauncherItemKind.File) return ShellIcon.Load(path!);
        return path == null ? null : _icons[item.Id] = ShellIcon.Load(path);
    }

    public void Activate(LauncherItem item)
    {
        switch (item.Kind)
        {
            case LauncherItemKind.Workspace:
                if (_workspaces.List.Find(item.Id) is { } workspace) _ = _workspaces.OpenAsync(workspace);
                return;
            case LauncherItemKind.Command when StaysOpen(item):
                _workspaces.SaveCurrent(item.Id[SaveId.Length..]);
                return;
            case LauncherItemKind.Command:
                Commands.FirstOrDefault(c => c.Name == item.Id)?.Run();
                return;
            case LauncherItemKind.Answer:
                try { System.Windows.Clipboard.SetDataObject(item.Id, true); }
                catch (System.Runtime.InteropServices.COMException) { /* pano başka programda açık */ }
                return;
            case LauncherItemKind.File:
                try { Process.Start(new ProcessStartInfo(item.Id) { UseShellExecute = true })?.Dispose(); }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { Debug.WriteLine(e); }
                return;
        }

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
