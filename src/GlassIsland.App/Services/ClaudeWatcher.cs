using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using GlassIsland.App.Native;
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
    readonly ClaudeHookTracker _hooks = new();
    readonly object _gate = new();
    Dictionary<string, ClaudeSession> _sessions = new();
    readonly Dictionary<string, (TranscriptFile File, DateTime LastSeen)> _files = new(StringComparer.OrdinalIgnoreCase);
    readonly WatchedFiles _watched = new(Path.Combine(ConfigDir, "projects"), "*.jsonl", TimeSpan.FromMinutes(1));
    Timer? _timer;
    int _busy;

    public ClaudeWatcher(IslandWindow window) => _window = window;

    public static string ConfigDir
    {
        get
        {
            var custom = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
            return !string.IsNullOrWhiteSpace(custom) ? custom
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
        }
    }

    public nint FocusWindow { get { lock (_gate) return (nint)_hooks.FocusWindow; } }

    public bool HandleHook(string body)
    {
        if (!ClaudeHook.TryParse(body, out var hook)) return false;
        var handle = hook.Event == "UserPromptSubmit" ? Win32.GetForegroundWindow() : 0;
        lock (_gate)
        {
            var now = DateTime.UtcNow;
            _hooks.Apply(hook, now, handle);
            Publish(now, hook.Event == "Stop");
        }
        _window.Machine.Permissions.Observe(hook);
        return true;
    }

    /// <summary>İzin adadan yanıtlandı; "onay bekliyor" durumu aracın bitmesini beklemesin.</summary>
    public void PermissionAnswered(string session)
    {
        lock (_gate)
        {
            _hooks.Answered(session);
            Publish(DateTime.UtcNow);
        }
    }

    public nint WindowOf(string session) { lock (_gate) return (nint)_hooks.WindowOf(session); }

    void Publish(DateTime now, bool stopped = false)
    {
        _window.Machine.Sessions.Update("Claude", ClaudeActivityTracker.List(_sessions, _hooks, now), now);
        if (_tracker.Update(_sessions, _hooks, now, stopped) is { } status)
            _window.Dispatcher.BeginInvoke(() => { _window.Machine.SetAi(status); _window.Refresh(); });
    }

    public void Start() => _timer = new Timer(_ => Poll(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));

    void Poll()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            var now = DateTime.UtcNow;
            var all = _watched.List(now);

            // Onay uzun sürse de oturumun token sayısını koru.
            HashSet<string> waiting;
            lock (_gate) waiting = _hooks.Waiting.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var cutoff = now - ClaudeActivityTracker.PendingWindow;
            var sessions = new Dictionary<string, ClaudeSession>(StringComparer.OrdinalIgnoreCase);
            var interrupted = new List<string>();
            var writes = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            var mainWrites = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            foreach (var group in all.GroupBy(f => ClaudeSessionKey.For(f.FullName), StringComparer.OrdinalIgnoreCase))
            {
                var id = Path.GetFileName(group.Key);
                var newest = group.MaxBy(f => f.LastWriteTimeUtc)!;
                if (newest.LastWriteTimeUtc < cutoff && !waiting.Contains(id)) continue;
                long tokens = 0;
                bool pending = false;
                string? folder = null, message = null;
                AiProgress? progress = null;
                foreach (var f in group)
                {
                    writes[f.FullName] = f.LastWriteTimeUtc;
                    if (f.Name.Equals(id + ".jsonl", StringComparison.OrdinalIgnoreCase))
                        mainWrites[id] = f.LastWriteTimeUtc;
                    var tf = Read(f.FullName, now);
                    if (f.Name.Equals(id + ".jsonl", StringComparison.OrdinalIgnoreCase))
                    {
                        (folder, message, progress) = (tf.Data.Folder, tf.Data.LastMessage, tf.Data.Progress);
                        if (tf.Data.Interrupted) interrupted.Add(id);
                    }
                    tokens += tf.Usage.Fresh;
                    if (f == newest) pending = tf.Pending;
                }
                sessions[id] = new ClaudeSession(newest.LastWriteTimeUtc, pending, tokens, folder, message, progress);
            }

            // Disk okurken kancaları bekletme. Yalnızca taramada gördüğümüz yolları kullan.
            lock (_gate)
            {
                _sessions = sessions;
                now = DateTime.UtcNow;
                _hooks.Refresh(now, LastWrite);
                foreach (var id in interrupted) _hooks.Answered(id);
                Publish(now);
            }
            _window.Machine.Permissions.Refresh(LastWrite);
            // Terminalde Esc kanca göndermez; kart açık kalmasın.
            foreach (var id in interrupted) _window.Machine.Permissions.Observe(new ClaudeHook(id, "Stop"));

            DateTime? LastWrite(string id, string? path) => path != null && writes.TryGetValue(path.Replace('/', '\\'), out var time)
                ? time : mainWrites.GetValueOrDefault(id);

            foreach (var old in _files.Where(f => now - f.Value.LastSeen > TimeSpan.FromHours(1)).Select(f => f.Key).ToList())
                _files.Remove(old);
        }
        catch { /* klasör yok ya da erişilemiyor */ }
        finally { Interlocked.Exchange(ref _busy, 0); }
    }

    TranscriptFile Read(string path, DateTime now)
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

    public void Dispose()
    {
        _timer?.Dispose();
        _watched.Dispose();
    }
}
