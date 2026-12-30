using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

[Collection("Dil")]
public sealed class EnglishTextTests : IDisposable
{
    static readonly DateTime Now = new(2026, 12, 22, 22, 0, 0, DateTimeKind.Utc);

    public EnglishTextTests() => Lang.Use("en");
    public void Dispose() => Lang.Use("");

    [Fact]
    public void TimerAlerts()
    {
        var timer = new IslandTimer();
        timer.StartCountdown(TimeSpan.FromMinutes(2), Now);
        timer.Update(Now.AddMinutes(2));
        Assert.Equal("Time’s up · 2:00", timer.Alert(Now.AddMinutes(2)));
        Lang.Use("");
        Assert.Equal("Süre doldu · 2:00", timer.Alert(Now.AddMinutes(2)));
        Lang.Use("en");
        timer.StartPomodoro(Now);
        timer.Update(Now.AddMinutes(25));
        Assert.Equal("Round 1 done · 5 min break", timer.Alert(Now.AddMinutes(25)));
        timer.Update(Now.AddMinutes(30));
        Assert.Equal("Break over · Round 2 started", timer.Alert(Now.AddMinutes(30)));
    }

    [Fact]
    public void OdaNameHasEnglishTranslation() => Assert.Equal("Oda chat", Lang.T("Oda sohbeti"));

    [Fact]
    public void Limits()
    {
        Assert.Equal("Claude · 5% of weekly limit left",
            LimitAlert.FormatMessage("Claude", LimitWindowKind.Week, LimitAlertKind.Low, 5));
        Assert.Equal("Codex · 5-hour limit reset",
            LimitAlert.FormatMessage("Codex", LimitWindowKind.FiveHour, LimitAlertKind.Reset, 0));
        var limits = new SourceLimits("Claude", new(49, Now.AddMinutes(192)), new(12, Now.AddDays(2)), Now);
        Assert.Equal("5 h 49% (3 h 12 min) · Week 12%", LimitFormatter.Summary(limits, Now));
        Assert.Equal("2 d 4 h", LimitFormatter.Remaining(Now.AddHours(52), Now));
        Assert.Equal("Under 1 min", LimitFormatter.Remaining(Now.AddSeconds(15), Now));
    }

    [Fact]
    public void AiMessages()
    {
        var tracker = new ClaudeActivityTracker();
        Assert.Equal("Claude is working (2 sessions)", tracker.Update([new(Now, false, 1), new(Now, true, 2)], Now)?.Text);
        Assert.Equal("Claude is done", tracker.Update([], Now)?.Text);
        Assert.True(AiStatus.TryParse("""{"state":"done","text":"Bitti"}""", Now, out var status));
        Assert.Equal("App", status.Source);
        Assert.Equal("Bitti", status.Text);
    }

    [Fact]
    public void Reminders()
    {
        Assert.Equal("Reminder", ReminderTime.Parse("@10dk", Now).Text);
        Assert.Equal(Now.AddMinutes(10), ReminderTime.Parse("@10 mins", Now).At);
        Assert.Equal("tomorrow 09:00", ReminderTime.Format(Now.Date.AddHours(33), Now));
        Assert.Equal("24 Dec 22:00", ReminderTime.Format(Now.AddDays(2), Now));
    }

    [Fact]
    public void CityNamesRoundTrip()
    {
        Assert.Equal("Istanbul", Lang.T("İstanbul"));
        Assert.Equal("London", Lang.T("Londra"));
        Assert.Equal("Beijing", Lang.T("Pekin"));
        foreach (var city in WorldClock.Cities)
        {
            Assert.True(Lang.EnglishTexts.ContainsKey(city.Name), city.Name);
            Assert.Same(city, WorldClock.Find(Lang.T(city.Name)));
        }
    }

    [Fact]
    public void ClockDifferences()
    {
        var london = WorldClock.Find("London")!;
        Assert.Equal("same time", WorldClock.Describe(london, Now, TimeZoneInfo.Utc).Difference);
        var east = WorldClock.Describe(WorldClock.Find("Istanbul")!, Now, TimeZoneInfo.Utc);
        Assert.Equal("+3 h", east.Difference);
        Assert.Equal("tomorrow", east.Day);
        var local = TimeZoneInfo.CreateCustomTimeZone("Local", TimeSpan.FromHours(7.5), "Local", "Local");
        var west = WorldClock.Describe(london, Now, local);
        Assert.Equal("-7 h 30 min", west.Difference);
        Assert.Equal("yesterday", west.Day);
    }

    [Fact]
    public void WeatherCodes()
    {
        Assert.Contains("&language=en&", Weather.SearchUrl("London"));
        Assert.Equal("Clear", Weather.Description(0));
        Assert.Equal("Overcast", Weather.Description(3));
        Assert.Equal("Rain", Weather.Description(63));
        Assert.Equal("Unknown", Weather.Description(-1));
        foreach (int code in new[] { 0, 1, 2, 3, 45, 48, 51, 53, 55, 56, 57, 61, 63, 65, 66, 67, 71, 73, 75, 77, 80, 81, 82, 85, 86, 95, 96, 99 })
        {
            var description = Weather.Description(code);
            Assert.NotEqual("Unknown", description);
            Assert.Contains(description, Lang.EnglishTexts.Values);
        }
    }

    [Theory]
    [InlineData("Şehir aranamadı")]
    [InlineData("Şehir bulunamadı")]
    [InlineData("Hava verisi alınamadı")]
    [InlineData("Takvim kaynağı geçersiz")]
    [InlineData("Takvim ayarı okunamadı")]
    [InlineData("HTTPS bağlantısı veya tam .ics yolu gir")]
    [InlineData("Takvim kaydedilemedi")]
    [InlineData("Takvim kaldırılamadı")]
    [InlineData("Takvim güncellenemedi")]
    public void StoredErrorKeysHaveTranslations(string key) => Assert.NotEqual(key, Lang.T(key));

    sealed class EmptyResults : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(new HttpResponseMessage { Content = new StringContent("""{"results":[]}""") });
    }

    [Fact]
    public async Task WeatherErrorFollowsLanguage()
    {
        using var feed = new WeatherFeed(null, new EmptyResults());
        Assert.False(await feed.SetCityAsync("x"));
        Assert.Equal("City not found", feed.Error);
        Lang.Use("");
        Assert.Equal("Şehir bulunamadı", feed.Error);
    }
}
