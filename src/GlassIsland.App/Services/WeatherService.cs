using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using GlassIsland.Core;

namespace GlassIsland.App.Services;

internal sealed class WeatherService : WeatherFeed
{
    readonly string _file;

    public static string DefaultPath => Path.Combine(Path.GetDirectoryName(AppSettings.DefaultPath)!, "weather.json");

    public WeatherService(string file, HttpMessageHandler? handler = null)
        : base(Load(file), handler ?? new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false })
    {
        _file = Path.GetFullPath(file);
    }

    static WeatherCity? Load(string file)
    {
        try
        {
            if (File.Exists(file) && JsonSerializer.Deserialize<WeatherCity>(File.ReadAllText(file)) is { } city && city.IsValid())
                return city;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { }
        return null;
    }

    protected override void SaveCity(WeatherCity? city)
    {
        try
        {
            if (city == null)
            {
                File.Delete(_file);
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            var temp = _file + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(city));
            File.Move(temp, _file, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* seçim bu oturumda geçerli */ }
    }
}
