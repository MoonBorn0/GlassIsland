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
    readonly Dictionary<string, TranscriptFile<GeminiTranscript>> _conversations = new();
    static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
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
        var home = Environment.GetEnvironmentVariable("CODEX_HOME");
        if (string.IsNullOrWhiteSpace(home)) home = Path.Combine(Home, ".codex");
        var today = now.ToLocalTime().Date;
        var seen = new HashSet<string>();
        foreach (var day in new[] { today, today.AddDays(-1) })
        {
            var dir = new DirectoryInfo(Path.Combine(home, "sessions", day.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture)));
            if (!dir.Exists) continue;
            foreach (var file in dir.EnumerateFiles("rollout-*.jsonl"))
            {
                if (now - file.LastWriteTimeUtc > CodexTranscript.Timeout) continue;
                seen.Add(file.FullName);
                var data = Read(file, _rollouts);
                if (data?.ReadStatus(file.LastWriteTimeUtc, now) is { } status) yield return status;
            }
        }
        foreach (var path in _rollouts.Keys.Where(p => !seen.Contains(p))) _rollouts.Remove(path);
    }

    IEnumerable<AiStatus> GeminiFiles(DateTime now)
    {
        var brain = new DirectoryInfo(Path.Combine(Home, ".gemini", "antigravity-cli", "brain"));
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
