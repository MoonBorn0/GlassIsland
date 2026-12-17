using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GlassIsland.Core;

namespace GlassIsland.App.Services;

internal sealed class UsageScanner
{
    readonly Dictionary<string, TranscriptFile<ClaudeDailyUsage>> _claude = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, TranscriptFile<CodexDailyUsage>> _codex = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, TranscriptFile<GeminiDailyUsage>> _gemini = new(StringComparer.OrdinalIgnoreCase);
    readonly byte[] _buffer = new byte[256 * 1024];
    static readonly EnumerationOptions Recursive = new()
    {
        RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint
    };

    public List<SourceUsage> Scan(string projects, string sessions, string brain, DateTime utcNow)
    {
        var result = new List<SourceUsage>();
        var cutoff = utcNow.AddDays(-31);
        var localNow = utcNow.ToLocalTime();
        ScanSource("Claude", () => new DirectoryInfo(projects).EnumerateFiles("*.jsonl", Recursive), _claude);
        // Eski bir oturum bugün devam etmiş olabilir. Klasör tarihine göre eleme yapma.
        ScanSource("Codex", () => new DirectoryInfo(sessions).EnumerateFiles("rollout-*.jsonl", Recursive)
            .Where(file => DateOnly.TryParseExact(Path.GetRelativePath(sessions, file.DirectoryName!),
                @"yyyy\\MM\\dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)), _codex);
        ScanSource("Gemini", () => new DirectoryInfo(brain).EnumerateDirectories()
            .Select(dir => new FileInfo(Path.Combine(dir.FullName, ".system_generated", "logs", "transcript.jsonl")))
            .Where(file => file.Exists), _gemini);
        return result;

        void ScanSource<T>(string source, Func<IEnumerable<FileInfo>> files, Dictionary<string, TranscriptFile<T>> cache)
            where T : DailyUsage, new()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool found = false;
            try
            {
                foreach (var file in files())
                {
                    found = true;
                    if (file.LastWriteTimeUtc < cutoff) continue;
                    seen.Add(file.FullName);
                    try
                    {
                        if (!cache.TryGetValue(file.FullName, out var reader)) cache[file.FullName] = reader = new();
                        if (reader.Length == file.Length) continue;
                        using var stream = file.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                        reader.Poll(stream, _buffer);
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }
            foreach (var path in cache.Keys.Where(path => !seen.Contains(path))) cache.Remove(path);
            if (found) result.Add(DailyUsage.Summary(source, cache.Values.Select(r => r.Data), localNow));
        }
    }
}
