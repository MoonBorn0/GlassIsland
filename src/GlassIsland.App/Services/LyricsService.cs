using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using GlassIsland.Core;

namespace GlassIsland.App.Services;

internal sealed class LyricsService : IDisposable
{
    readonly IslandWindow _window;
    readonly LyricsFeed _feed;
    CancellationTokenSource? _pending;
    bool _disposed;

    public LyricsService(IslandWindow window)
    {
        _window = window;
        _feed = new LyricsFeed(new HttpClientHandler
        {
            UseCookies = false,
            AllowAutoRedirect = false,
            AutomaticDecompression = System.Net.DecompressionMethods.All
        });
    }

    public void Start()
    {
        _window.LyricsOn = true;
        _window.SongChanged += OnSongChanged;
        OnSongChanged();
    }

    void OnSongChanged()
    {
        _pending?.Cancel();
        _pending?.Dispose();
        _pending = null;
        if (_disposed || _window.Song is not { } song) return;
        var cts = _pending = new CancellationTokenSource();
        _ = LookupAsync(song, cts.Token);
    }

    async Task LookupAsync(SongQuery song, CancellationToken token)
    {
        try
        {
            await Task.Delay(1000, token);
            TimeSpan duration = TimeSpan.Zero;
            for (int attempt = 0; attempt < 5; attempt++)
            {
                token.ThrowIfCancellationRequested();
                var timeline = await _window.Dispatcher.InvokeAsync(() => _window.ReadTimeline?.Invoke());
                if (timeline is { } t && t.Duration > TimeSpan.Zero) { duration = t.Duration; break; }
                if (attempt < 4) await Task.Delay(1000, token);
            }
            if (duration < TimeSpan.FromSeconds(45) || duration > TimeSpan.FromMinutes(15)) return;
            var lines = await _feed.FindAsync(song, duration, token);
            if (lines == null || lines.Count == 0 || token.IsCancellationRequested) return;
            await _window.Dispatcher.InvokeAsync(() =>
            {
                if (!_disposed && _window.Song == song) _window.SetLyrics(lines);
            });
        }
        catch (OperationCanceledException) { }
        catch { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _window.SongChanged -= OnSongChanged;
        _pending?.Cancel();
        _pending?.Dispose();
        _pending = null;
        try { _window.Dispatcher.Invoke(() => { _window.LyricsOn = false; _window.SetLyrics(null); }); } catch { }
        _feed.Dispose();
    }
}
