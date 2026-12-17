using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using GlassIsland.Core;

namespace GlassIsland.App.Services;

internal sealed class CliWatcher(IslandWindow window) : IDisposable
{
    readonly CliActivityTracker _codex = new("Codex"), _gemini = new("Gemini");
    readonly Dictionary<string, TranscriptFile<CodexTranscript>> _rollouts = new();
    SourceLimits? _lastLimits;
    readonly Dictionary<string, TranscriptFile<GeminiTranscript>> _conversations = new();
    static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    internal static string Brain => Path.Combine(Home, ".gemini", "antigravity-cli", "brain");
    internal static string Sessions
    {
        get
        {
            var home = Environment.GetEnvironmentVariable("CODEX_HOME");
            return Path.Combine(string.IsNullOrWhiteSpace(home) ? Path.Combine(Home, ".codex") : home, "sessions");
        }
    }
    Timer? _timer;
    int _busy;

    public void Start() => _timer = new Timer(_ => Poll(), null, 1000, 2000);

    void Poll()
    {
        if (Interlocked.Exchange(ref _busy, 1) != 0) return;
        try
        {
            var now = DateTime.UtcNow;
            Update(_codex, CodexFiles(now), now);
            Update(_gemini, GeminiFiles(now), now);
        }
        finally { Interlocked.Exchange(ref _busy, 0); }
    }

    void Update(CliActivityTracker tracker, IEnumerable<AiStatus> sessions, DateTime now)
    {
        try
        {
            if (tracker.Update(sessions, now) is { } status)
                window.Dispatcher.BeginInvoke(() => { window.Machine.SetAi(status); window.Refresh(); });
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (ArgumentException) { /* geçersiz CODEX_HOME */ }
        catch (OverflowException) { /* bozuk token sayısı */ }
    }

    IEnumerable<AiStatus> CodexFiles(DateTime now)
    {
        var sessions = Sessions;
        var today = now.ToLocalTime().Date;
        var seen = new HashSet<string>();
        FileInfo? newest = null;
        for (int i = 0; i < 7; i++)
        {
            var day = today.AddDays(-i);
            var dir = new DirectoryInfo(Path.Combine(sessions, day.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture)));
            if (!dir.Exists) continue;
            foreach (var file in dir.EnumerateFiles("rollout-*.jsonl"))
            {
                if (newest == null || file.LastWriteTimeUtc > newest.LastWriteTimeUtc) newest = file;
                if (i > 1 || now - file.LastWriteTimeUtc > CodexTranscript.Timeout) continue;
                seen.Add(file.FullName);
                var data = Read(file, _rollouts);
                if (data?.ReadStatus(file.LastWriteTimeUtc, now) is { } status) yield return status;
            }
        }
        // Codex kapalıyken de yalnızca en son yazılan kaydı izlemeye devam et.
        if (newest != null && seen.Add(newest.FullName)) Read(newest, _rollouts);
        foreach (var path in _rollouts.Keys.Where(p => !seen.Contains(p))) _rollouts.Remove(path);
        var limits = _rollouts.Values.Select(r => r.Data.Limits).OfType<SourceLimits>().MaxBy(l => l.UpdatedAt);
        if (limits != null && limits != _lastLimits && (_lastLimits == null || limits.UpdatedAt >= _lastLimits.UpdatedAt))
        {
            _lastLimits = limits;
            window.Dispatcher.BeginInvoke(() => { window.Machine.SetLimits(limits); window.Refresh(); });
        }
    }

    IEnumerable<AiStatus> GeminiFiles(DateTime now)
    {
        var brain = new DirectoryInfo(Brain);
        var seen = new HashSet<string>();
        if (brain.Exists)
        {
            foreach (var dir in brain.EnumerateDirectories())
            {
                var file = new FileInfo(Path.Combine(dir.FullName, ".system_generated", "logs", "transcript.jsonl"));
                if (!file.Exists || now - file.LastWriteTimeUtc > TimeSpan.FromMinutes(10)) continue;
                seen.Add(file.FullName);
                if (now - file.LastWriteTimeUtc < GeminiTranscript.ActiveWindow &&
                    Read(file, _conversations).ReadStatus(file.LastWriteTimeUtc, now) is { } status)
                    yield return status;
            }
        }
        foreach (var path in _conversations.Keys.Where(p => !seen.Contains(p))) _conversations.Remove(path);
    }

    static T Read<T>(FileInfo file, Dictionary<string, TranscriptFile<T>> files) where T : class, ITranscript, new()
    {
        if (!files.TryGetValue(file.FullName, out var reader)) files[file.FullName] = reader = new();
        try
        {
            using var stream = file.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            reader.Poll(stream);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return reader.Data;
    }

    public void Dispose() => _timer?.Dispose();
}
