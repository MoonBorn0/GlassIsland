using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GlassIsland.Core;

namespace GlassIsland.App.Services;

internal sealed class CalendarService : IDisposable
{
    const int MaxBytes = 10 * 1024 * 1024;
    readonly object _gate = new();
    string? _error;
    readonly string _settingsFile;
    readonly HttpClient _http;
    readonly Timer _timer;
    CalendarSource? _source;
    CalendarFeed? _feed;
    CancellationTokenSource? _pending;
    Task _refresh = Task.CompletedTask;
    bool _started, _disposed;

    public static string DefaultPath => Path.Combine(Path.GetDirectoryName(AppSettings.DefaultPath)!, "calendar.dat");

    public CalendarService(string settingsFile, HttpMessageHandler? handler = null)
    {
        _settingsFile = settingsFile;
        _http = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("GlassIsland");
        _timer = new Timer(state => _ = RefreshAsync());
    }

    public string? Label => _source?.Label;
    public string? Error => _error is { } key ? Lang.T(key) : null;

    /// <summary>Arka plan iş parçacığından da çağrılabilir.</summary>
    public event Action? Changed;

    public IReadOnlyList<CalendarEvent> Events(DateTime from, DateTime to)
    {
        CalendarFeed? feed;
        lock (_gate) feed = _feed;
        if (feed == null) return [];
        lock (feed) return feed.Events(from, to, TimeZoneInfo.Local);
    }

    public void Start()
    {
        lock (_gate)
        {
            if (_started || _disposed) return;
            _started = true;
            if (_source == null && File.Exists(_settingsFile))
            {
                try
                {
                    var data = ProtectedData.Unprotect(File.ReadAllBytes(_settingsFile), null, DataProtectionScope.CurrentUser);
                    if (!CalendarSource.TryParse(Encoding.UTF8.GetString(data), out _source))
                        _error = "Takvim kaynağı geçersiz";
                }
                catch { _error = "Takvim ayarı okunamadı"; }
            }
        }
        Changed?.Invoke();
        _ = RefreshAsync();
    }

    /// <summary>Takvimi gösteren yer kalmadı: yenilemeyi durdurur, okunan takvimi bellekten atar.</summary>
    public void Stop()
    {
        lock (_gate)
        {
            if (!_started || _disposed) return;
            _started = false;
            Replace(null);
        }
        Changed?.Invoke();
    }

    public bool Set(string text)
    {
        if (!CalendarSource.TryParse(text, out var source) || source == null)
        {
            _error = "HTTPS bağlantısı veya tam .ics yolu gir";
            return false;
        }
        lock (_gate)
        {
            if (_disposed) return false;
            try
            {
                var data = ProtectedData.Protect(Encoding.UTF8.GetBytes(source.Location), null, DataProtectionScope.CurrentUser);
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_settingsFile))!);
                File.WriteAllBytes(_settingsFile, data);
            }
            catch
            {
                _error = "Takvim kaydedilemedi";
                return false;
            }
            Replace(source);
        }
        Changed?.Invoke();
        _ = RefreshAsync();
        return true;
    }

    public void Clear()
    {
        lock (_gate)
        {
            if (_disposed) return;
            try
            {
                File.Delete(_settingsFile);
                Replace(null);
            }
            catch { _error = "Takvim kaldırılamadı"; }
        }
        Changed?.Invoke();
    }

    void Replace(CalendarSource? source)
    {
        _timer.Change(Timeout.Infinite, Timeout.Infinite);
        _source = source;
        _feed = null;
        _error = null;
        _pending?.Cancel();
        _pending = null;
        _refresh = Task.CompletedTask;
    }

    public Task RefreshAsync()
    {
        lock (_gate)
        {
            if (_disposed || _source is not { } source) return Task.CompletedTask;
            if (!_refresh.IsCompleted) return _refresh;
            var pending = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            _pending = pending;
            return _refresh = Task.Run(() => RefreshAsync(source, pending));
        }
    }

    async Task RefreshAsync(CalendarSource source, CancellationTokenSource pending)
    {
        CalendarFeed? feed = null;
        try
        {
            var token = pending.Token;
            token.ThrowIfCancellationRequested();
            string text = source.IsUrl
                ? await DownloadAsync(new Uri(source.Location), token)
                : await ReadAsync(File.OpenRead(source.Location), token);
            feed = CalendarFeed.Parse(text);
        }
        catch { /* Hata ayrıntıları gizli bağlantıyı içerebilir. */ }

        lock (_gate)
        {
            pending.Dispose();
            if (_disposed || _pending != pending) return;
            _pending = null;
            if (feed != null) _feed = feed;
            _error = feed == null ? "Takvim güncellenemedi" : null;
            if (_started) _timer.Change(TimeSpan.FromMinutes(feed == null ? 1 : 30), Timeout.InfiniteTimeSpan);
        }
        Changed?.Invoke();
    }

    async Task<string> DownloadAsync(Uri url, CancellationToken token)
    {
        for (int redirects = 0; redirects <= 5 && url.Scheme == Uri.UriSchemeHttps; redirects++)
        {
            using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
            if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
            {
                if (response.Headers.Location is not { } next) break;
                url = new Uri(url, next);
                continue;
            }
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxBytes) break;
            return await ReadAsync(await response.Content.ReadAsStreamAsync(token), token);
        }
        throw new InvalidDataException();
    }

    static async Task<string> ReadAsync(Stream stream, CancellationToken token)
    {
        using (stream)
        using (var data = new MemoryStream())
        {
            var buffer = new byte[81920];
            int count;
            while ((count = await stream.ReadAsync(buffer, token)) > 0)
            {
                if (data.Length + count > MaxBytes) throw new InvalidDataException();
                data.Write(buffer, 0, count);
            }
            return Encoding.UTF8.GetString(data.GetBuffer(), 0, (int)data.Length);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _timer.Dispose();
            _pending?.Cancel();
            _http.Dispose();
        }
    }
}
