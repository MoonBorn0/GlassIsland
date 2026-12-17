using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using GlassIsland.Core;

namespace GlassIsland.App.Services;

/// <summary>
/// Claude Code'un konuşma kayıtlarını (~/.claude/projects/**/*.jsonl) izler.
/// En son yazılan kayıt 15 sn içinde değiştiyse "Claude çalışıyor" + token gösterir.
/// </summary>
internal sealed class ClaudeWatcher : IDisposable
{
    readonly IslandWindow _window;
    readonly ClaudeActivityTracker _tracker = new();
    readonly Dictionary<string, (TranscriptAccumulator Acc, long Offset, DateTime LastSeen)> _files = new(StringComparer.OrdinalIgnoreCase);
    Timer? _timer;
    int _busy;

    public ClaudeWatcher(IslandWindow window) => _window = window;

    static string Root()
    {
        var custom = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
        var baseDir = !string.IsNullOrWhiteSpace(custom)
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
        return Path.Combine(baseDir, "projects");
    }

    public void Start() => _timer = new Timer(_ => Poll(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));

    void Poll()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            var now = DateTime.UtcNow;
            var latest = FindLatest();
            long tokens = 0;
            if (latest != null) tokens = ReadNew(latest.FullName, now).Total;

            var status = _tracker.Update(latest?.LastWriteTimeUtc, tokens, now);
            if (status != null)
                _window.Dispatcher.BeginInvoke(() => { _window.Machine.SetAi(status); _window.Refresh(); });

            // Bir saattir dokunulmayan dosyaların sayaçlarını bırak.
            foreach (var old in _files.Where(f => now - f.Value.LastSeen > TimeSpan.FromHours(1)).Select(f => f.Key).ToList())
                _files.Remove(old);
        }
        catch { /* klasör yok ya da erişilemiyor */ }
        finally { Interlocked.Exchange(ref _busy, 0); }
    }

    static FileInfo? FindLatest()
    {
        var root = new DirectoryInfo(Root());
        if (!root.Exists) return null;
        FileInfo? latest = null;
        foreach (var f in root.EnumerateFiles("*.jsonl", SearchOption.AllDirectories))
            if (latest == null || f.LastWriteTimeUtc > latest.LastWriteTimeUtc) latest = f;
        return latest;
    }

    /// <summary>Dosyanın yalnızca yeni eklenen tam satırlarını okur.</summary>
    TokenUsage ReadNew(string path, DateTime now)
    {
        if (!_files.TryGetValue(path, out var entry)) entry = (new TranscriptAccumulator(), 0, now);

        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (fs.Length < entry.Offset) entry = (new TranscriptAccumulator(), 0, now); // dosya kısaldı: baştan say
        if (fs.Length > entry.Offset)
        {
            fs.Position = entry.Offset;
            var bytes = new byte[fs.Length - entry.Offset];
            int read = 0;
            while (read < bytes.Length)
            {
                int n = fs.Read(bytes, read, bytes.Length - read);
                if (n == 0) break;
                read += n;
            }
            int lastNewline = Array.LastIndexOf(bytes, (byte)'\n', Math.Max(0, read - 1));
            if (read > 0 && lastNewline >= 0)
            {
                foreach (var line in Encoding.UTF8.GetString(bytes, 0, lastNewline).Split('\n'))
                    entry.Acc.Add(line.TrimEnd('\r'));
                entry.Offset += lastNewline + 1;
            }
        }
        entry.LastSeen = now;
        _files[path] = entry;
        return entry.Acc.Usage;
    }

    public void Dispose() => _timer?.Dispose();
}
