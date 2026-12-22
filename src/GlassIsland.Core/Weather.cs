using System.Text.Json;
using System.Text.Json.Serialization;

namespace GlassIsland.Core;

public sealed record WeatherCity(string Name, string? Admin, string? Country,
    [property: JsonRequired] double Latitude, [property: JsonRequired] double Longitude)
{
    public bool IsValid() => !string.IsNullOrWhiteSpace(Name) && Latitude is >= -90 and <= 90 && Longitude is >= -180 and <= 180;
}

public sealed record WeatherDay(int Code, double Max, double Min);
public sealed record WeatherData(double Temperature, double Apparent, int Code, bool IsDay, IReadOnlyList<WeatherDay> Days);

public static class Weather
{
    public static string SearchUrl(string name) =>
        $"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(name)}&count=1&language={Lang.Culture.TwoLetterISOLanguageName}&format=json";

    public static string ForecastUrl(WeatherCity city) =>
        FormattableString.Invariant($"https://api.open-meteo.com/v1/forecast?latitude={city.Latitude:F2}&longitude={city.Longitude:F2}") +
        "&current=temperature_2m,apparent_temperature,weather_code,is_day&daily=weather_code,temperature_2m_max,temperature_2m_min&forecast_days=3&timezone=auto";

    public static WeatherCity? ParseCity(string? json) => Parse<WeatherCity>(json, root =>
    {
        var results = root.GetProperty("results");
        if (results.GetArrayLength() == 0) return null;
        var item = results[0];
        var city = new WeatherCity(item.GetProperty("name").GetString() ?? "",
            item.TryGetProperty("admin1", out var admin) ? admin.GetString() : null,
            item.TryGetProperty("country", out var country) ? country.GetString() : null,
            item.GetProperty("latitude").GetDouble(), item.GetProperty("longitude").GetDouble());
        return city.IsValid() ? city : null;
    });

    public static WeatherData? ParseForecast(string? json) => Parse<WeatherData>(json, root =>
    {
        var current = root.GetProperty("current");
        var daily = root.GetProperty("daily");
        var codes = daily.GetProperty("weather_code");
        var max = daily.GetProperty("temperature_2m_max");
        var min = daily.GetProperty("temperature_2m_min");
        int day = current.GetProperty("is_day").GetInt32();
        if (day is not (0 or 1) || codes.GetArrayLength() != 3 || max.GetArrayLength() != 3 || min.GetArrayLength() != 3)
            return null;
        var days = new WeatherDay[3];
        for (int i = 0; i < days.Length; i++)
            days[i] = new(codes[i].GetInt32(), Temperature(max[i]), Temperature(min[i]));
        return new(Temperature(current.GetProperty("temperature_2m")), Temperature(current.GetProperty("apparent_temperature")),
            current.GetProperty("weather_code").GetInt32(), day == 1, days);
    });

    static double Temperature(JsonElement element)
    {
        double value = element.GetDouble();
        return double.IsFinite(value) ? value : throw new FormatException();
    }

    static T? Parse<T>(string? json, Func<JsonElement, T?> read) where T : class
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            return read(doc.RootElement);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or ArgumentException)
        {
            return null;
        }
    }

    public static string Description(int code) => code switch
    {
        // Açık ve kapalı, ayarlardaki anahtarlardan farklı çevrilir.
        0 => Lang.English ? Lang.T("Açık hava") : "Açık",
        1 => Lang.T("Az bulutlu"), 2 => Lang.T("Parçalı bulutlu"),
        3 => Lang.English ? Lang.T("Kapalı hava") : "Kapalı",
        45 => Lang.T("Sisli"), 48 => Lang.T("Kırağılı sis"),
        51 => Lang.T("Hafif çisenti"), 53 => Lang.T("Çisenti"), 55 => Lang.T("Yoğun çisenti"),
        56 => Lang.T("Donan çisenti"), 57 => Lang.T("Yoğun donan çisenti"),
        61 => Lang.T("Hafif yağmur"), 63 => Lang.T("Yağmur"), 65 => Lang.T("Kuvvetli yağmur"),
        66 => Lang.T("Donan yağmur"), 67 => Lang.T("Kuvvetli donan yağmur"),
        71 => Lang.T("Hafif kar"), 73 => Lang.T("Kar"), 75 => Lang.T("Yoğun kar"), 77 => Lang.T("Kar tanecikleri"),
        80 => Lang.T("Hafif sağanak"), 81 => Lang.T("Sağanak"), 82 => Lang.T("Şiddetli sağanak"),
        85 => Lang.T("Kar sağanağı"), 86 => Lang.T("Yoğun kar sağanağı"),
        95 => Lang.T("Gök gürültülü sağanak"), 96 => Lang.T("Dolulu fırtına"), 99 => Lang.T("Şiddetli dolulu fırtına"),
        _ => Lang.T("Bilinmiyor"),
    };

    public static string Glyph(int code, bool isDay) => code switch
    {
        0 => isDay ? "\uE706" : "\uE708",
        95 or 96 or 99 => "\uE945",
        _ => "\uE753",
    };
}

public class WeatherFeed : IDisposable
{
    readonly HttpClient _http;
    readonly SemaphoreSlim _request = new(1, 1);
    readonly object _gate = new();
    string? _error;
    int _version;
    DateTime _next;

    public WeatherCity? City { get; private set; }
    public WeatherData? Current { get; private set; }
    public DateTime Updated { get; private set; }
    public string? Error => _error is { } key ? Lang.T(key) : null;
    public event Action? Changed;

    public WeatherFeed(WeatherCity? city, HttpMessageHandler handler)
    {
        City = city;
        _http = new(handler) { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 1024 * 1024 };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("GlassIsland");
    }

    public bool IsOld(DateTime now) => Current != null && now - Updated > TimeSpan.FromHours(3);

    public async Task<bool> SetCityAsync(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        int version;
        lock (_gate) version = ++_version;
        await _request.WaitAsync().ConfigureAwait(false);
        WeatherCity? city;
        try
        {
            lock (_gate) if (version != _version) return false;
            var json = await GetAsync(Weather.SearchUrl(name.Trim())).ConfigureAwait(false);
            city = Weather.ParseCity(json);
            lock (_gate)
            {
                if (version != _version) return false;
                if (city != null) ChangeCity(city);
                else _error = json == null ? "Şehir aranamadı" : "Şehir bulunamadı";
            }
        }
        finally { _request.Release(); }
        Changed?.Invoke();
        return city != null;
    }

    public void ClearCity()
    {
        lock (_gate)
        {
            _version++;
            ChangeCity(null);
        }
        Changed?.Invoke();
    }

    void ChangeCity(WeatherCity? city)
    {
        City = city;
        Current = null;
        Updated = _next = default;
        _error = null;
        SaveCity(city);
    }

    protected virtual void SaveCity(WeatherCity? city) { }

    public async Task RefreshIfStaleAsync(DateTime now)
    {
        if (!_request.Wait(0)) return;
        try
        {
            WeatherCity? city;
            int version;
            lock (_gate)
            {
                city = City;
                if (city == null || now < _next) return;
                version = _version;
            }
            var data = Weather.ParseForecast(await GetAsync(Weather.ForecastUrl(city)).ConfigureAwait(false));
            lock (_gate)
            {
                if (version != _version) return;
                _next = now.AddMinutes(data == null ? 2 : 30);
                _error = data == null ? "Hava verisi alınamadı" : null;
                if (data != null)
                {
                    Current = data;
                    Updated = now;
                }
            }
        }
        finally { _request.Release(); }
        Changed?.Invoke();
    }

    async Task<string?> GetAsync(string url)
    {
        try
        {
            using var response = await _http.GetAsync(url).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or InvalidOperationException)
        {
            return null;
        }
    }

    public void Dispose() => _http.Dispose();
}
