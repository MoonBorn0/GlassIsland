using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using GlassIsland.Core;

namespace GlassIsland.App.Services;

/// <summary>İndirilenler klasöründeki yarım dosyaların adını ve boyunu izler; dosyaları hiç açmaz.</summary>
internal sealed class DownloadService : IDisposable
{
    readonly IslandWindow _window;
    readonly AppSettings _settings;
    readonly string _folder;
    readonly object _gate = new();
    readonly DownloadTracker _tracker = new();
    readonly Timer _timer;
    FileSystemWatcher? _watcher;
    bool _disposed;

    public DownloadService(IslandWindow window, AppSettings settings, string folder)
    {
        (_window, _settings, _folder) = (window, settings, folder);
        _timer = new Timer(_ => Measure());
    }

    public void Start()
    {
        try
        {
            _watcher = new FileSystemWatcher(_folder) { NotifyFilter = NotifyFilters.FileName, InternalBufferSize = 32768 };
            _watcher.Created += (_, e) => { lock (_gate) { _tracker.Add(e.Name!); Watch(); } };
            _watcher.Deleted += (_, e) => { lock (_gate) _tracker.Removed(e.Name!); };
            _watcher.Renamed += (_, e) => Renamed(e.OldName ?? "", e.Name ?? "");
            _watcher.Error += (_, _) => Scan(); // olay kaçtı
            _watcher.EnableRaisingEvents = true;
            Scan();
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException) { /* klasör yok */ }
    }

    void Scan()
    {
        try
        {
            lock (_gate)
            {
                foreach (var file in Directory.EnumerateFiles(_folder)) _tracker.Add(Path.GetFileName(file));
                Watch();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // Yarım dosya yokken zamanlayıcı durur.
    void Watch() => _timer.Change(_tracker.Any ? 1000 : Timeout.Infinite, 1000);

    void Renamed(string from, string to)
    {
        DownloadInfo? done;
        var path = Path.Combine(_folder, to);
        lock (_gate)
        {
            done = _tracker.Renamed(from, to, SizeOf(path) ?? 0);
            Watch();
        }
        if (done != null) Measure(done with { Path = path });
    }

    void Measure(DownloadInfo? done = null)
    {
        var now = DateTime.UtcNow;
        DownloadInfo? current;
        lock (_gate)
        {
            foreach (var file in _tracker.Files)
                if (SizeOf(Path.Combine(_folder, file)) is { } size) _tracker.Size(file, size, now);
                else _tracker.Removed(file);
            if (!_tracker.Any) Watch();
            current = _tracker.Current(now);
        }
        _window.Dispatcher.BeginInvoke(() =>
        {
            if (_disposed) return;
            bool show = _settings.ShowDownloads;
            _window.Machine.SetDownload(show ? current : null, now);
            if (show && done != null) _window.Machine.DownloadFinished(done, now);
        });
    }

    static long? SizeOf(string path)
    {
        try { return new FileInfo(path) is { Exists: true } file ? file.Length : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Biten dosyayı klasöründe seçili gösterir; dosyayı açmaz.</summary>
    internal static void Reveal(DownloadInfo download)
    {
        if (download.Path != null) Reveal(download.Path);
    }

    /// <summary>Dosyayı ya da klasörü Gezgin'de seçili gösterir.</summary>
    internal static void Reveal(string path)
    {
        if (!Path.Exists(path)) return;
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\""))?.Dispose(); }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException) { }
    }

    /// <summary>Kullanıcının İndirilenler klasörü (taşınmış olabilir); bulunamazsa boş.</summary>
    internal static string Folder()
    {
        var id = new Guid("374DE290-123F-4565-9164-39C4925E467B");
        int result = SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out var path);
        try
        {
            return result == 0 ? Marshal.PtrToStringUni(path)! : "";
        }
        finally { Marshal.FreeCoTaskMem(path); }
    }

    [DllImport("shell32.dll")]
    static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);

    public void Dispose()
    {
        _disposed = true;
        _watcher?.Dispose();
        _timer.Dispose();
    }
}
