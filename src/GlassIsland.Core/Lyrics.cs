using System.Text.Json;
using System.Text.RegularExpressions;

namespace GlassIsland.Core;

public sealed record LyricLine(TimeSpan At, string Text);
public sealed record SongQuery(string Title, string Artist);

public static class Lyrics
{
    static readonly Regex Cleanup = new(@"\s*[([][^\])]*\b(?:official|video|audio|lyric|visualizer|remaster|klip|HD|4K)[^\])]*[\])]", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex Remaster = new(@"\s+-\s+.*\bremaster(?:ed)?\b.*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex Stamp = new(@"\[(\d{1,3}):(\d{2})(?:\.(\d{2,3}))?\]", RegexOptions.Compiled);
    static readonly string[] Browsers = { "chrome", "msedge", "firefox", "opera", "brave", "vivaldi", "308046B0AF4A39CB" };

    public static SongQuery? QueryFor(string title, string artist, string appId, bool music)
    {
        if (string.IsNullOrWhiteSpace(title)) return null;
        title = title.Trim(); artist = artist?.Trim() ?? ""; appId ??= "";
        if (Browsers.Any(b => appId.Contains(b, StringComparison.OrdinalIgnoreCase)))
        {
            if (title.Contains(" - ", StringComparison.Ordinal))
            {
                var parts = title.Split(new[] { " - " }, 2, StringSplitOptions.None);
                artist = parts[0].Trim(); title = parts[1].Trim();
            }
            else if (title.Contains(" – ", StringComparison.Ordinal))
            {
                var parts = title.Split(new[] { " – " }, 2, StringSplitOptions.None);
                artist = parts[0].Trim(); title = parts[1].Trim();
            }
            else if (artist.EndsWith(" - Topic", StringComparison.OrdinalIgnoreCase)) artist = artist[..^8].Trim();
            else if (artist.EndsWith("VEVO", StringComparison.OrdinalIgnoreCase)) artist = artist[..^4].Trim();
            else return null;
        }
        else if (!music || string.IsNullOrWhiteSpace(artist)) return null;
        title = Remaster.Replace(Cleanup.Replace(title, ""), "").Trim();
        return title.Length == 0 || artist.Length == 0 ? null : new(title, artist);
    }

    public static IReadOnlyList<LyricLine> Parse(string? lrc)
    {
        var result = new List<(LyricLine Line, int Order)>();
        if (string.IsNullOrEmpty(lrc)) return Array.Empty<LyricLine>();
        int order = 0;
        foreach (var raw in lrc.Split('\n'))
        {
            var line = raw.TrimEnd('\r'); var stamps = Stamp.Matches(line);
            if (stamps.Count == 0) continue;
            string text = Stamp.Replace(line, "");
            foreach (Match stamp in stamps)
            {
                int minute = int.Parse(stamp.Groups[1].Value), second = int.Parse(stamp.Groups[2].Value);
                if (second > 59) continue;
                string fraction = stamp.Groups[3].Value;
                int millis = fraction.Length == 0 ? 0 : int.Parse(fraction.PadRight(3, '0'));
                result.Add((new(TimeSpan.FromMilliseconds(minute * 60000L + second * 1000L + millis), text), order++));
            }
        }
        return result.OrderBy(x => x.Line.At).ThenBy(x => x.Order).Select(x => x.Line).ToArray();
    }

    public static int IndexAt(IReadOnlyList<LyricLine> lines, TimeSpan position)
    {
        int found = -1;
        for (int i = 0; i < lines.Count && lines[i].At <= position; i++) found = i;
        return found;
    }

    public static string GetUrl(SongQuery q, TimeSpan duration) => $"https://lrclib.net/api/get?track_name={Uri.EscapeDataString(q.Title)}&artist_name={Uri.EscapeDataString(q.Artist)}&duration={(long)duration.TotalSeconds}";
    public static string SearchUrl(SongQuery q) => $"https://lrclib.net/api/search?track_name={Uri.EscapeDataString(q.Title)}&artist_name={Uri.EscapeDataString(q.Artist)}";

    static (double? Duration, IReadOnlyList<LyricLine>? Lines) Read(JsonElement item)
    {
        double? d = item.TryGetProperty("duration", out var dur) && dur.ValueKind == JsonValueKind.Number && dur.TryGetDouble(out var dv) ? dv : null;
        string? lrc = item.TryGetProperty("syncedLyrics", out var synced) && synced.ValueKind == JsonValueKind.String ? synced.GetString() : null;
        var lines = Parse(lrc);
        return (d, lines.Count > 0 ? lines : null);
    }

    static T? Safe<T>(string? json, Func<JsonElement, T?> read) where T : class
    {
        try { if (string.IsNullOrWhiteSpace(json)) return null; using var doc = JsonDocument.Parse(json); return read(doc.RootElement); }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or OverflowException) { return null; }
    }

    public static IReadOnlyList<LyricLine>? ParseGet(string json, TimeSpan duration) => Safe(json, root =>
    {
        if (root.ValueKind != JsonValueKind.Object) return null;
        var item = Read(root);
        return item.Lines != null && item.Duration is { } d && Math.Abs(d - duration.TotalSeconds) <= 3 ? item.Lines : null;
    });

    public static IReadOnlyList<LyricLine>? PickSearch(string json, TimeSpan duration) => Safe(json, root =>
    {
        if (root.ValueKind != JsonValueKind.Array) return null;
        (double Diff, IReadOnlyList<LyricLine> Lines)? best = null;
        foreach (var item in root.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var read = Read(item);
            if (read.Lines == null || read.Duration is not { } d) continue;
            double diff = Math.Abs(d - duration.TotalSeconds);
            if (diff <= 3 && (best == null || diff < best.Value.Diff)) best = (diff, read.Lines);
        }
        return best?.Lines;
    });
}

public sealed class LyricsFeed : IDisposable
{
    readonly HttpClient _http;
    readonly Dictionary<(SongQuery Query, long Seconds), IReadOnlyList<LyricLine>?> _cache = new();
    readonly Queue<(SongQuery Query, long Seconds)> _order = new();
    readonly object _gate = new();

    public LyricsFeed(HttpMessageHandler handler)
    {
        _http = new(handler) { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 2 * 1024 * 1024 };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("lyrics-client/1.0");
    }

    public async Task<IReadOnlyList<LyricLine>?> FindAsync(SongQuery q, TimeSpan duration, CancellationToken ct)
    {
        long seconds = (long)duration.TotalSeconds; var key = (q, seconds);
        lock (_gate) if (_cache.TryGetValue(key, out var cached)) return cached;
        try
        {
            using var response = await _http.GetAsync(Lyrics.GetUrl(q, duration), ct).ConfigureAwait(false);
            IReadOnlyList<LyricLine>? lines = null;
            if ((int)response.StatusCode >= 500) return null;
            if (response.IsSuccessStatusCode)
                lines = Lyrics.ParseGet(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false), duration);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound || lines == null)
            {
                using var search = await _http.GetAsync(Lyrics.SearchUrl(q), ct).ConfigureAwait(false);
                if (search.IsSuccessStatusCode) lines = Lyrics.PickSearch(await search.Content.ReadAsStringAsync(ct).ConfigureAwait(false), duration);
                else return null; // sunucu hatası ya da "yavaşla": sonra yeniden denensin
            }
            lock (_gate)
            {
                if (!_cache.ContainsKey(key)) { _cache[key] = lines; _order.Enqueue(key); while (_order.Count > 30) _cache.Remove(_order.Dequeue()); }
            }
            return lines;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or InvalidOperationException) { return null; }
    }

    public void Dispose() => _http.Dispose();
}
