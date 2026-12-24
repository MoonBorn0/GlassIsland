using System.Collections.Concurrent;
using System.IO.Enumeration;

namespace GlassIsland.Core;

public sealed class WatchedFiles(string root, string pattern, TimeSpan fullScan) : IDisposable
{
    readonly object _gate = new();
    readonly Dictionary<string, FileInfo> _files = new(StringComparer.OrdinalIgnoreCase);
    readonly ConcurrentQueue<string> _dirty = new();
    FileSystemWatcher? _watcher;
    DateTime? _lastScan;
    int _error;
    bool _disposed;

    public IReadOnlyCollection<FileInfo> List(DateTime now)
    {
        lock (_gate)
        {
            if (_disposed) return Array.Empty<FileInfo>();
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
            {
                Reset();
                return Array.Empty<FileInfo>();
            }

            var dir = new DirectoryInfo(root);
            var errored = Interlocked.Exchange(ref _error, 0) != 0;
            if (errored) DisposeWatcher();

            // Tarama sırasında olan değişiklikler kaçmasın diye izleyici tam taramadan önce başlar.
            if (_watcher == null) TryStartWatcher(dir.FullName);

            if (errored || _watcher == null || _lastScan is not { } last || now - last >= fullScan)
            {
                while (_dirty.TryDequeue(out _)) { }
                _files.Clear();
                try
                {
                    foreach (var f in dir.EnumerateFiles(pattern, SearchOption.AllDirectories))
                        _files[f.FullName] = f;
                    _lastScan = now;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    if (!Directory.Exists(root)) { Reset(); return Array.Empty<FileInfo>(); }
                    _lastScan = null;
                }
            }

            DrainDirty();
            return _files.Values.ToArray();
        }
    }

    void DrainDirty()
    {
        if (_dirty.IsEmpty) return;
        var batch = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (_dirty.TryDequeue(out var path)) batch.Add(path);
        foreach (var path in batch)
        {
            try
            {
                var fi = new FileInfo(path);
                if (fi.Exists && FileSystemName.MatchesSimpleExpression(pattern, fi.Name))
                    _files[fi.FullName] = fi;
                else
                    _files.Remove(fi.FullName);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
            {
                _files.Remove(path);
            }
        }
    }

    void TryStartWatcher(string path)
    {
        FileSystemWatcher? w = null;
        try
        {
            w = new FileSystemWatcher(path, pattern)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
                InternalBufferSize = 65536,
            };
            FileSystemEventHandler onEvent = (_, e) => _dirty.Enqueue(e.FullPath);
            w.Changed += onEvent;
            w.Created += onEvent;
            w.Deleted += onEvent;
            w.Renamed += (_, e) =>
            {
                _dirty.Enqueue(e.OldFullPath);
                _dirty.Enqueue(e.FullPath);
            };
            w.Error += (_, _) => Interlocked.Exchange(ref _error, 1);
            w.EnableRaisingEvents = true;
            _watcher = w;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or PlatformNotSupportedException)
        {
            w?.Dispose();
        }
    }

    void Reset()
    {
        DisposeWatcher();
        _files.Clear();
        _lastScan = null;
        while (_dirty.TryDequeue(out _)) { }
        Interlocked.Exchange(ref _error, 0);
    }

    void DisposeWatcher()
    {
        _watcher?.Dispose();
        _watcher = null;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            Reset();
        }
    }
}
