using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using GlassIsland.Core;

namespace GlassIsland.App.Services;

/// <summary>
/// Claude Code'un konuşma kayıtlarını (~/.claude/projects/**/*.jsonl) izler.
/// Ana oturum ve alt ajan dosyaları tek oturum sayılır; aynı anda çalışan oturumların tokenları toplanır.
/// </summary>
internal sealed class ClaudeWatcher : IDisposable
{
    readonly IslandWindow _window;
    readonly ClaudeActivityTracker _tracker = new();
    readonly Dictionary<string, (TranscriptFile File, DateTime LastSeen)> _files = new(StringComparer.OrdinalIgnoreCase);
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
            var root = new DirectoryInfo(Root());
            var all = root.Exists
                ? root.EnumerateFiles("*.jsonl", SearchOption.AllDirectories).ToList()
                : new List<FileInfo>();

            // Son 5 dakikada yazılmış bir dosyası olan oturumlar ilgimizi çeker; onların tüm dosyalarını oku.
            var cutoff = now - ClaudeActivityTracker.PendingWindow;
            var sessions = new List<ClaudeSession>();
            foreach (var group in all.GroupBy(f => ClaudeSessionKey.For(f.FullName), StringComparer.OrdinalIgnoreCase))
            {
                if (group.Max(f => f.LastWriteTimeUtc) < cutoff) continue;
                long tokens = 0;
                FileInfo newest = group.OrderByDescending(f => f.LastWriteTimeUtc).First();
                bool pending = false;
                foreach (var f in group)
                {
                    var tf = Read(f.FullName, now);
                    if (tf == null) continue;
                    tokens += tf.Usage.Fresh;
                    if (f == newest) pending = tf.Pending;
                }
                sessions.Add(new ClaudeSession(newest.LastWriteTimeUtc, pending, tokens));
            }

            var status = _tracker.Update(sessions, now);
            if (status != null)
                _window.Dispatcher.BeginInvoke(() => { _window.Machine.SetAi(status); _window.Refresh(); });

            foreach (var old in _files.Where(f => now - f.Value.LastSeen > TimeSpan.FromHours(1)).Select(f => f.Key).ToList())
                _files.Remove(old);
        }
        catch { /* klasör yok ya da erişilemiyor */ }
        finally { Interlocked.Exchange(ref _busy, 0); }
    }

    TranscriptFile? Read(string path, DateTime now)
    {
        if (!_files.TryGetValue(path, out var entry)) entry = (new TranscriptFile(), now);
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            entry.File.Poll(fs);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        _files[path] = (entry.File, now);
        return entry.File;
    }

    public void Dispose() => _timer?.Dispose();
}
