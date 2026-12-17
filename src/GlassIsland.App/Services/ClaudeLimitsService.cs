using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using GlassIsland.Core;

namespace GlassIsland.App.Services;

/// <summary>
/// Claude limitlerini Claude girişinin kendi anahtarıyla api/oauth/usage'dan 3 dakikada bir okur.
/// Anahtar yoksa, süresi dolmuşsa ya da istek başarısızsa sessizce geçer (statusLine yolu yine çalışır).
/// </summary>
internal sealed class ClaudeLimitsService(IslandWindow window) : IDisposable
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    Timer? _timer;
    int _busy;

    public void Start() => _timer = new Timer(_ => _ = PollAsync(), null, TimeSpan.FromSeconds(2), TimeSpan.FromMinutes(3));

    async Task PollAsync()
    {
        if (Interlocked.Exchange(ref _busy, 1) != 0) return;
        try
        {
            var path = Path.Combine(ClaudeWatcher.ConfigDir, ".credentials.json");
            if (!File.Exists(path)) return;
            var token = ClaudeUsageApi.ReadAccessToken(await File.ReadAllTextAsync(path), DateTime.UtcNow);
            if (token == null) return;

            using var req = new HttpRequestMessage(HttpMethod.Get, ClaudeUsageApi.Url);
            req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
            req.Headers.TryAddWithoutValidation("anthropic-beta", ClaudeUsageApi.Beta);
            req.Headers.TryAddWithoutValidation("User-Agent", "GlassIsland");
            using var res = await Http.SendAsync(req);
            if (!res.IsSuccessStatusCode) return;
            var limits = ClaudeUsageApi.Parse(await res.Content.ReadAsStringAsync(), DateTime.UtcNow);
            if (limits == null || window.Dispatcher.HasShutdownStarted) return;
            _ = window.Dispatcher.BeginInvoke(() =>
            {
                window.Machine.SetLimits(limits);
                window.Refresh();
            });
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException) { }
        finally { Interlocked.Exchange(ref _busy, 0); }
    }

    public void Dispose() => _timer?.Dispose();
}
