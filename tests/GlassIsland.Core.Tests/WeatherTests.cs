using System.Net;
using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public sealed class WeatherTests
{
    const string Search = """{"results":[{"name":"İzmir","admin1":"İzmir","country":"Türkiye","latitude":38.423,"longitude":27.138}]}""";
    const string Forecast = """
        {"current":{"temperature_2m":13.5,"apparent_temperature":12,"weather_code":1,"is_day":1},
         "daily":{"weather_code":[0,61,3],"temperature_2m_max":[15,17,18],"temperature_2m_min":[5,6,7]}}
        """;

    [Fact]
    public void ParsesAndBuildsUrls()
    {
        var city = Weather.ParseCity(Search);
        Assert.Equal(new WeatherCity("İzmir", "İzmir", "Türkiye", 38.423, 27.138), city);
        Assert.Contains("name=%C4%B0zmir%20%26%20A&count=1&language=tr&format=json", Weather.SearchUrl("İzmir & A"));
        Assert.Contains("latitude=38.42&longitude=27.14&", Weather.ForecastUrl(city!));
        var data = Weather.ParseForecast(Forecast)!;
        Assert.Equal(13.5, data.Temperature);
        Assert.Equal(12, data.Apparent);
        Assert.True(data.IsDay);
        Assert.Equal(1, data.Code);
        Assert.Equal(new WeatherDay(61, 17, 6), data.Days[1]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("null")]
    [InlineData("!")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"results":[]}""")]
    [InlineData("""{"results":[{"name":"x","latitude":91,"longitude":0}]}""")]
    [InlineData("""{"current":null,"daily":{}}""")]
    public void RejectsInvalidJson(string? json)
    {
        Assert.Null(Weather.ParseCity(json));
        Assert.Null(Weather.ParseForecast(json));
        Assert.Null(Weather.ParseForecast(Forecast.Replace("[5,6,7]", "[5,null,7]")));
        Assert.Null(Weather.ParseForecast(Forecast.Replace("13.5", "1e999")));
    }

    [Fact]
    public void AllWeatherCodesHaveLabelsAndSupportedGlyphs()
    {
        foreach (int code in new[] { 0,1,2,3,45,48,51,53,55,56,57,61,63,65,66,67,71,73,75,77,80,81,82,85,86,95,96,99 })
        {
            Assert.NotEqual(Weather.Description(-1), Weather.Description(code));
            Assert.Equal(code == 0 ? "\uE706" : code >= 95 ? "\uE945" : "\uE753", Weather.Glyph(code, true));
        }
        Assert.Equal("\uE708", Weather.Glyph(0, false));
    }

    sealed class Handler : HttpMessageHandler
    {
        public readonly Queue<Task<string>> Answers = new();
        public int Count;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Count++;
            Assert.Equal("https", request.RequestUri!.Scheme);
            Assert.Equal("GlassIsland", request.Headers.UserAgent.ToString());
            return new(HttpStatusCode.OK) { Content = new StringContent(await Answers.Dequeue()) };
        }
    }

    [Fact]
    public async Task RefreshRespectsSelectionRetryAndAge()
    {
        var handler = new Handler();
        using var feed = new WeatherFeed(null, handler);
        var now = DateTime.UnixEpoch;
        await feed.RefreshIfStaleAsync(now);
        Assert.False(await feed.SetCityAsync(" "));
        Assert.Equal(0, handler.Count);
        foreach (var answer in new[] { Search, Forecast, "!", Forecast }) handler.Answers.Enqueue(Task.FromResult(answer));
        Assert.True(await feed.SetCityAsync("İzmir"));
        await feed.RefreshIfStaleAsync(now);
        Assert.NotNull(feed.Current);
        Assert.False(feed.IsOld(now.AddHours(3)));
        Assert.True(feed.IsOld(now.AddMinutes(181)));
        await feed.RefreshIfStaleAsync(now.AddMinutes(29));
        Assert.Equal(2, handler.Count);
        await feed.RefreshIfStaleAsync(now.AddMinutes(30));
        Assert.NotNull(feed.Error);
        Assert.NotNull(feed.Current);
        await feed.RefreshIfStaleAsync(now.AddMinutes(31));
        Assert.Equal(3, handler.Count);
        await feed.RefreshIfStaleAsync(now.AddMinutes(32));
        Assert.Null(feed.Error);
        Assert.Equal(4, handler.Count);
    }

    [Fact]
    public async Task ClearDiscardsPendingSearchAndOversizedResponsesAreRejected()
    {
        var handler = new Handler();
        var pending = new TaskCompletionSource<string>();
        handler.Answers.Enqueue(pending.Task);
        handler.Answers.Enqueue(Task.FromResult(Search + new string(' ', 1024 * 1024)));
        using var feed = new WeatherFeed(null, handler);
        var search = feed.SetCityAsync("İzmir");
        feed.ClearCity();
        pending.SetResult(Search);
        Assert.False(await search);
        Assert.Null(feed.City);
        Assert.False(await feed.SetCityAsync("İzmir"));
        Assert.Null(feed.City);
        Assert.NotNull(feed.Error);
    }

    [Fact]
    public async Task OldForecastCannotReplaceNewSelection()
    {
        var handler = new Handler();
        var pending = new TaskCompletionSource<string>();
        handler.Answers.Enqueue(pending.Task);
        handler.Answers.Enqueue(Task.FromResult(Search));
        using var feed = new WeatherFeed(new("A", "", "", 1, 2), handler);
        var refresh = feed.RefreshIfStaleAsync(DateTime.UnixEpoch);
        await feed.RefreshIfStaleAsync(DateTime.UnixEpoch);
        var change = feed.SetCityAsync("İzmir");
        Assert.Equal(1, handler.Count);
        pending.SetResult(Forecast);
        await refresh;
        Assert.True(await change);
        Assert.Equal("İzmir", feed.City?.Name);
        Assert.Null(feed.Current);
        feed.ClearCity();
        Assert.Null(feed.City);
    }
}
