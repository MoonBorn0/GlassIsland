using System;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using GlassIsland.Core;

namespace GlassIsland.App.Launcher;

/// <summary>TCMB'nin günlük kurları. Yalnızca döviz sorulunca indirilir; istekte tutar ya da para birimi geçmez.</summary>
internal sealed class RatesService(string file)
{
    const string Url = "https://www.tcmb.gov.tr/kurlar/today.xml";
    static readonly TimeSpan Fresh = TimeSpan.FromHours(6), Retry = TimeSpan.FromMinutes(1);
    static readonly HttpClient Http = new(new HttpClientHandler { UseCookies = false }) { Timeout = TimeSpan.FromSeconds(25) }; // sunucu ilk bağlantıda 10 saniye bekletebiliyor

    public static string DefaultPath => Path.Combine(Path.GetDirectoryName(AppSettings.DefaultPath)!, "rates.xml");

    DateTime _readAt, _triedAt;
    Task? _loading;

    public ExchangeRates? Current { get; private set; }
    bool Stale => Current == null || DateTime.UtcNow - _readAt > Fresh;

    /// <summary>Kurlar eskiyse yeniler; indirilemezse eldeki (tarihi sonuçta yazar) kalır.</summary>
    public Task RefreshAsync()
    {
        if (_loading is { IsCompleted: false }) return _loading;
        if (!Stale || DateTime.UtcNow - _triedAt < Retry) return Task.CompletedTask;
        _triedAt = DateTime.UtcNow;
        return _loading = LoadAsync();
    }

    async Task LoadAsync()
    {
        try
        {
            if (Current == null && File.Exists(file))
            {
                Current = ExchangeRates.Parse(await File.ReadAllTextAsync(file));
                _readAt = File.GetLastWriteTimeUtc(file);
            }
            if (!Stale) return;
            var xml = await Http.GetStringAsync(Url);
            if (ExchangeRates.Parse(xml) is not { } rates) return;
            Current = rates;
            _readAt = DateTime.UtcNow;
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllTextAsync(file, xml);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException or InvalidOperationException) { }
    }
}
