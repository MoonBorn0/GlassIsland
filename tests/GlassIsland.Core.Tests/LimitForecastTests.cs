using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

[Collection("Dil")]
public class LimitForecastTests
{
    static readonly DateTime T = new(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);

    static SourceLimits Limits(string source, DateTime at, double used, DateTime reset, LimitWindow? week = null) =>
        new(source, new LimitWindow(used, reset), week, at);

    [Fact]
    public void RecentPaceProjectsTheSpecifiedExhaustionTime()
    {
        var f = new LimitForecaster();
        f.Add(Limits("Claude", T.AddMinutes(-30), 40, T.AddHours(3)));
        f.Add(Limits("Claude", T, 60, T.AddHours(3)));
        Assert.Equal(T.AddHours(1), f.For("claude", T)!.RunsOutAtUtc);
    }

    [Fact]
    public void SlowPaceLastsUntilResetAndEqualPaceHasNoInformation()
    {
        var f = new LimitForecaster();
        f.Add(Limits("A", T.AddMinutes(-30), 40, T.AddHours(3)));
        f.Add(Limits("A", T, 41, T.AddHours(3)));
        Assert.Equal(new LimitForecast(LimitWindowKind.FiveHour, null), f.For("A", T));
        f.Add(Limits("B", T.AddMinutes(-30), 40, T.AddHours(3)));
        f.Add(Limits("B", T, 40, T.AddHours(3)));
        Assert.Null(f.For("B", T));
    }

    [Fact]
    public void SingleSampleUsesWindowAverageAndStaleAndDuplicateSamplesAreIgnored()
    {
        var f = new LimitForecaster();
        f.Add(Limits("A", T, 50, T.AddHours(3)));
        Assert.Equal(T.AddHours(2), f.For("A", T)!.RunsOutAtUtc);
        f.Add(Limits("A", T, 99, T.AddHours(3)));
        Assert.Equal(T.AddHours(2), f.For("A", T)!.RunsOutAtUtc);
        Assert.Null(f.For("A", T.AddMinutes(16)));
    }

    [Fact]
    public void WeeklyAverageProjectsOneDayAndSourcesAreIndependent()
    {
        var f = new LimitForecaster();
        var week = new LimitWindow(80, T.AddDays(3));
        f.Add(new SourceLimits("A", null, week, T));
        f.Add(Limits("B", T, 10, T.AddHours(3)));
        Assert.Equal(T.AddDays(1), f.For("A", T)!.RunsOutAtUtc);
        Assert.NotNull(f.For("B", T));
        f.Clear();
        Assert.Null(f.For("A", T));
    }

    [Fact]
    public void ForecastHonorsMinimumElapsedUsageAndResetBoundaries()
    {
        var f = new LimitForecaster();
        f.Add(Limits("TooEarly", T, 50, T.AddHours(4).AddMinutes(50)));
        Assert.Null(f.For("TooEarly", T));
        f.Add(Limits("LowUsage", T, 4, T.AddHours(3)));
        Assert.Null(f.For("LowUsage", T));
        f.Add(new SourceLimits("WeekTooEarly", null, new LimitWindow(80, T.AddDays(6).AddHours(23)), T));
        Assert.Null(f.For("WeekTooEarly", T));
        f.Add(new SourceLimits("WeekLasts", null, new LimitWindow(5, T.AddDays(3)), T));
        Assert.Null(f.For("WeekLasts", T));
        f.Add(Limits("Reset", T, 90, T));
        Assert.Null(f.For("Reset", T));
        f.Add(Limits("Full", T, 100, T.AddHours(2)));
        Assert.Null(f.For("Full", T));
    }

    [Fact]
    public void LookbackDropsOldSamplesAndPastProjectionClampsToNow()
    {
        var f = new LimitForecaster();
        f.Add(Limits("Lookback", T.AddMinutes(-60), 10, T.AddHours(3)));
        f.Add(Limits("Lookback", T.AddMinutes(-30), 40, T.AddHours(3)));
        f.Add(Limits("Lookback", T, 60, T.AddHours(3)));
        Assert.Equal(T.AddHours(1), f.For("Lookback", T)!.RunsOutAtUtc);

        var fast = new LimitForecaster();
        fast.Add(Limits("Fast", T.AddMinutes(-30), 20, T.AddHours(3)));
        fast.Add(Limits("Fast", T, 95, T.AddHours(3)));
        Assert.Equal(T.AddMinutes(5), fast.For("Fast", T.AddMinutes(5))!.RunsOutAtUtc);
    }

    [Fact]
    public void NewWindowClearsOldPaceSamples()
    {
        var f = new LimitForecaster();
        f.Add(Limits("A", T.AddMinutes(-30), 40, T.AddHours(3)));
        f.Add(Limits("A", T, 60, T.AddHours(3)));
        f.Add(Limits("A", T.AddMinutes(1), 10, T.AddHours(3)));
        Assert.Equal(new LimitForecast(LimitWindowKind.FiveHour, null), f.For("A", T.AddMinutes(1)));
    }

    [Fact]
    public void TextUsesUiLanguageForWeekdayAndHasTurkishAndEnglishForms()
    {
        var saturday = new LimitForecast(LimitWindowKind.Week, T.AddDays(6));
        var now = T;
        Lang.Use("");
        Assert.Equal("Hafta bu hızla cumartesi biter", LimitForecaster.Text(saturday, T.AddDays(6), now));
        Assert.Equal("Hafta bu hızla bugün biter", LimitForecaster.Text(saturday, T, now));
        Assert.Equal("Hafta bu hızla yarın biter", LimitForecaster.Text(saturday, T.AddDays(1), now));
        Assert.Equal("Bu hızla yeter", LimitForecaster.Text(new(LimitWindowKind.FiveHour, null), null, now));
        Assert.Equal("Bu hızla ~13:00 biter", LimitForecaster.Text(new(LimitWindowKind.FiveHour, T.AddHours(1)), T.AddHours(1), now));
        Lang.Use("en");
        Assert.Equal("Week runs out Saturday at this pace", LimitForecaster.Text(saturday, T.AddDays(6), now));
        Assert.Equal("Week runs out today at this pace", LimitForecaster.Text(saturday, T, now));
        Assert.Equal("Week runs out tomorrow at this pace", LimitForecaster.Text(saturday, T.AddDays(1), now));
        Assert.Equal("Enough at this pace", LimitForecaster.Text(new(LimitWindowKind.FiveHour, null), null, now));
        Assert.Equal("Runs out ~13:00 at this pace", LimitForecaster.Text(new(LimitWindowKind.FiveHour, T.AddHours(1)), T.AddHours(1), now));
        Lang.Use("");
    }
}
