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

    // Codex uygulamasında eski bir sohbete devam edilince kayıt, sohbetin açıldığı günün klasöründe büyür.
    // Codex dosyayı açık tuttuğu için klasör listesi ve dosya olayları büyümeyi göstermez;
    // bu yüzden eski gün klasörlerine 10 sn'de bir, son 2 gün ile etkin eski dosyalara her 2 sn'de bir bakılır.
    const int CodexDays = 30;
    static readonly TimeSpan CodexOldScan = TimeSpan.FromSeconds(10);
    readonly GrowthTracker _codexGrowth = new(CodexTranscript.Timeout);
    readonly HashSet<string> _codexActive = new(StringComparer.OrdinalIgnoreCase);
    DateTime _codexOldScanned, _codexDay;
    FileInfo? _codexOldNewest;

    IEnumerable<AiStatus> CodexFiles(DateTime now)
    {
        var sessions = Sessions;
        var today = now.ToLocalTime().Date;
        var scanOld = today != _codexDay || now - _codexOldScanned >= CodexOldScan;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        FileInfo? newest = scanOld ? null : _codexOldNewest, oldNewest = null;
        var open = new List<AiSession>();
        var days = scanOld ? CodexDays : 2;
        for (int i = 0; i < days; i++)
        {
            var day = today.AddDays(-i);
            var dir = new DirectoryInfo(Path.Combine(sessions, day.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture)));
            if (!dir.Exists) continue;
            foreach (var file in dir.EnumerateFiles("rollout-*.jsonl"))
            {
                visited.Add(file.FullName);
                if (newest == null || file.LastWriteTimeUtc > newest.LastWriteTimeUtc) newest = file;
                if (i > 1 && (oldNewest == null || file.LastWriteTimeUtc > oldNewest.LastWriteTimeUtc)) oldNewest = file;
                if (CheckCodex(file, isNew: i <= 1, now, seen, open) is { } status) yield return status;
            }
        }
        if (scanOld)
        {
            _codexOldScanned = now;
            _codexDay = today;
            _codexOldNewest = oldNewest;
            _codexActive.IntersectWith(visited);
        }
        else
        {
            foreach (var path in _codexActive.ToList())
            {
                if (visited.Contains(path)) continue;
                var file = new FileInfo(path);
                if (!file.Exists) { _codexActive.Remove(path); continue; }
                if (newest == null || file.LastWriteTimeUtc > newest.LastWriteTimeUtc) newest = file;
                if (_codexOldNewest == null || file.LastWriteTimeUtc > _codexOldNewest.LastWriteTimeUtc) _codexOldNewest = file;
                if (CheckCodex(file, isNew: false, now, seen, open) is { } status) yield return status;
            }
        }
        window.Machine.Sessions.Update("Codex", open, now);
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

    AiStatus? CheckCodex(FileInfo file, bool isNew, DateTime now, HashSet<string> seen, List<AiSession> open)
    {
        if (!_codexGrowth.IsActive(file.FullName, LengthOf(file), isNew, now))
        {
            _codexActive.Remove(file.FullName);
            return null;
        }
        _codexActive.Add(file.FullName);
        seen.Add(file.FullName);
        var data = Read(file, _rollouts);
        if (data?.ReadSession(file.Name, file.LastWriteTimeUtc, now) is { } session) open.Add(session);
        return data?.ReadStatus(file.LastWriteTimeUtc, now);
    }

    // Antigravity yüzlerce konuşma klasörü tutar; her 2 sn'de hepsine bakmak yerine Windows'un dosya değişikliği
    // bildirimiyle yalnızca son 10 dakikada yazılan dökümleri izleriz. Tam tarama dakikada bir yedektir.
    static readonly TimeSpan GeminiFullScan = TimeSpan.FromMinutes(1), GeminiRecent = TimeSpan.FromMinutes(10);
    readonly HashSet<string> _geminiHot = new(StringComparer.OrdinalIgnoreCase);
    readonly System.Collections.Concurrent.ConcurrentQueue<string> _geminiChanged = new();
    FileSystemWatcher? _geminiWatch;
    DateTime _geminiScanned;

    IEnumerable<AiStatus> GeminiFiles(DateTime now)
    {
        var brain = new DirectoryInfo(Brain);
        var seen = new HashSet<string>();
        if (brain.Exists)
        {
            WatchGemini(brain.FullName);
            if (now - _geminiScanned > GeminiFullScan || _geminiWatch == null)
            {
                _geminiScanned = now;
                _geminiHot.Clear();
                foreach (var dir in brain.EnumerateDirectories())
                    _geminiHot.Add(Path.Combine(dir.FullName, ".system_generated", "logs", "transcript.jsonl"));
            }
            while (_geminiChanged.TryDequeue(out var changed)) _geminiHot.Add(changed);

            foreach (var path in _geminiHot.ToList())
            {
                var file = new FileInfo(path);
                if (!file.Exists || now - file.LastWriteTimeUtc > GeminiRecent)
                {
                    _geminiHot.Remove(path);
                    continue;
                }
                seen.Add(file.FullName);
                if (now - file.LastWriteTimeUtc < GeminiTranscript.ActiveWindow &&
                    Read(file, _conversations).ReadStatus(file.LastWriteTimeUtc, now) is { } status)
                    yield return status;
            }
        }
        foreach (var path in _conversations.Keys.Where(p => !seen.Contains(p))) _conversations.Remove(path);
    }

    void WatchGemini(string brain)
    {
        if (_geminiWatch != null) return;
        try
        {
            var w = new FileSystemWatcher(brain, "transcript.jsonl")
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            };
            FileSystemEventHandler onChange = (_, e) => _geminiChanged.Enqueue(e.FullPath);
            w.Changed += onChange;
            w.Created += onChange;
            w.Renamed += (_, e) => _geminiChanged.Enqueue(e.FullPath);
            // Taşma olursa bir sonraki turda tam tarama yap.
            w.Error += (_, _) => _geminiScanned = DateTime.MinValue;
            w.EnableRaisingEvents = true;
            _geminiWatch = w;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { }
    }

    // Klasör listesindeki boyut, dosya açık tutulurken güncellenmez; gerçek boyut dosya açılarak okunur.
    static long LengthOf(FileInfo file)
    {
        try
        {
            using var handle = File.OpenHandle(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return RandomAccess.GetLength(handle);
        }
        catch (IOException) { return 0; }
        catch (UnauthorizedAccessException) { return 0; }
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

    public void Dispose()
    {
        _timer?.Dispose();
        _geminiWatch?.Dispose();
    }
}
