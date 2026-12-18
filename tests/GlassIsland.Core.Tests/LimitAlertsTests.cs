using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class LimitAlertsTests
{
    static readonly DateTime T0 = new(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);

    static SourceLimits Limits(string source, double? fiveUsed, DateTime? fiveReset, double? weekUsed = null, DateTime? weekReset = null, DateTime? updatedAt = null) =>
        new(
            source,
            fiveUsed is double fu ? new LimitWindow(fu, fiveReset ?? T0.AddHours(3)) : null,
            weekUsed is double wu ? new LimitWindow(wu, weekReset ?? T0.AddDays(5)) : null,
            updatedAt ?? T0);

    [Fact]
    public void ThresholdCrossing_AlertsOnceBelowTenPercent_AndExpiresAfterSixSeconds()
    {
        var alerts = new LimitAlerts();

        Assert.Null(alerts.Update(Limits("Claude", 85, T0.AddHours(3)), T0));
        // Tam %10 kalan eşik altı değildir.
        Assert.Null(alerts.Update(Limits("Claude", 90, T0.AddHours(3)), T0.AddMinutes(1)));

        var at = T0.AddMinutes(2);
        var alert = alerts.Update(Limits("Claude", 92, T0.AddHours(3)), at);
        Assert.NotNull(alert);
        Assert.Equal("Claude", alert!.Source);
        Assert.Equal(LimitWindowKind.FiveHour, alert.Window);
        Assert.Equal(LimitAlertKind.Low, alert.Kind);
        Assert.Equal(8, alert.RemainingPercent);
        Assert.Equal("Claude · 5 saatlik limitin %8'i kaldı", alert.Message);
        Assert.Equal(at + LimitAlerts.LowDuration, alert.Until);

        Assert.NotNull(alerts.Current(at.AddSeconds(5.9)));
        Assert.Null(alerts.Current(at.AddSeconds(6)));
    }

    [Fact]
    public void SameWindow_DoesNotRepeatWhileBelowThreshold()
    {
        var alerts = new LimitAlerts();
        var first = alerts.Update(Limits("Claude", 92, T0.AddHours(3)), T0);
        Assert.NotNull(first);

        // Süre dolmadan ve dolduktan sonra %10 altında kalan güncellemeler tekrar uyarmaz.
        Assert.Same(first, alerts.Update(Limits("Claude", 94, T0.AddHours(3)), T0.AddSeconds(2)));
        Assert.Null(alerts.Current(T0.AddSeconds(6)));
        Assert.Null(alerts.Update(Limits("Claude", 96, T0.AddHours(3)), T0.AddSeconds(10)));
        Assert.Null(alerts.Update(Limits("Claude", 99, T0.AddHours(3)), T0.AddMinutes(5)));
    }

    [Fact]
    public void RisingAboveTenPercent_RearmsLowAlertWithoutTriggeringReset()
    {
        var alerts = new LimitAlerts();
        Assert.NotNull(alerts.Update(Limits("Claude", 92, T0.AddHours(3)), T0));
        Assert.Null(alerts.Current(T0.AddSeconds(6)));

        // %8 -> %12 (+4 puan): yenilenme sayılmaz, ancak tekrar uyarma hakkı açılır.
        Assert.Null(alerts.Update(Limits("Claude", 88, T0.AddHours(3)), T0.AddMinutes(1)));

        var again = alerts.Update(Limits("Claude", 91, T0.AddHours(3)), T0.AddMinutes(2));
        Assert.NotNull(again);
        Assert.Equal(LimitAlertKind.Low, again!.Kind);
        Assert.Equal("Claude · 5 saatlik limitin %9'u kaldı", again.Message);
    }

    [Fact]
    public void Reset_WhenResetsAtUtcPasses_AlertsOnceForFourSeconds_AndDoesNotDuplicateOnFreshPoll()
    {
        var alerts = new LimitAlerts();
        var resetAt = T0.AddHours(1);
        Assert.NotNull(alerts.Update(Limits("Claude", 92, resetAt), T0));
        Assert.Null(alerts.Current(T0.AddSeconds(6)));

        // Sıfırlanma zamanı gelince tek seferlik yenilenme bildirimi çıkar.
        var reset = alerts.Current(resetAt);
        Assert.NotNull(reset);
        Assert.Equal(LimitAlertKind.Reset, reset!.Kind);
        Assert.Equal(LimitWindowKind.FiveHour, reset.Window);
        Assert.Equal("Claude · 5 saatlik limit yenilendi", reset.Message);
        Assert.Equal(resetAt + LimitAlerts.ResetDuration, reset.Until);

        Assert.NotNull(alerts.Current(resetAt.AddSeconds(3.9)));
        Assert.Null(alerts.Current(resetAt.AddSeconds(4)));

        // Sonraki tiklerde ve yeni pencerenin ilk verisi geldiğinde ikinci kez yenilendi demez.
        Assert.Null(alerts.Current(resetAt.AddSeconds(30)));
        Assert.Null(alerts.Update(Limits("Claude", 0, resetAt.AddHours(5)), resetAt.AddMinutes(1)));

        // Yeni pencere tekrar %10 altına inerse yeniden uyarır.
        var nextLow = alerts.Update(Limits("Claude", 94, resetAt.AddHours(5)), resetAt.AddMinutes(20));
        Assert.NotNull(nextLow);
        Assert.Equal(LimitAlertKind.Low, nextLow!.Kind);
        Assert.Equal("Claude · 5 saatlik limitin %6'sı kaldı", nextLow.Message);
    }

    [Fact]
    public void Reset_WhenRemainingJumpsByThirtyPointsOrMore_AlertsReset()
    {
        var alerts = new LimitAlerts();
        var resetAt = T0.AddHours(3);
        Assert.NotNull(alerts.Update(Limits("Claude", 92, resetAt), T0));
        Assert.Null(alerts.Current(T0.AddSeconds(6)));

        // +29 puan (8 -> 37): yenilenme eşiğinin altında.
        Assert.Null(alerts.Update(Limits("Claude", 63, resetAt), T0.AddMinutes(5)));

        // Tekrar düşür ve +30 puan sıçramayı doğrula (8 -> 38).
        Assert.NotNull(alerts.Update(Limits("Claude", 92, resetAt), T0.AddMinutes(6)));
        Assert.Null(alerts.Current(T0.AddMinutes(6).AddSeconds(6)));

        var reset = alerts.Update(Limits("Claude", 62, resetAt.AddHours(5)), T0.AddMinutes(7));
        Assert.NotNull(reset);
        Assert.Equal(LimitAlertKind.Reset, reset!.Kind);
        Assert.Equal("Claude · 5 saatlik limit yenilendi", reset.Message);
    }

    [Fact]
    public void FiveHourAndWeekWindows_AreTrackedIndependently()
    {
        var alerts = new LimitAlerts();
        var fiveReset = T0.AddHours(2);
        var weekReset = T0.AddDays(4);

        // Önce yalnızca 5 saatlik düşer.
        var fiveAlert = alerts.Update(Limits("Claude", 92, fiveReset, 50, weekReset), T0);
        Assert.NotNull(fiveAlert);
        Assert.Equal(LimitWindowKind.FiveHour, fiveAlert!.Window);
        alerts.Dismiss(T0.AddSeconds(1));

        // Ardından haftalık düşer: 5 saatlik zaten uyarmış olsa da haftalık kendi uyarısını üretir.
        var weekAlert = alerts.Update(Limits("Claude", 93, fiveReset, 95, weekReset), T0.AddMinutes(10));
        Assert.NotNull(weekAlert);
        Assert.Equal(LimitWindowKind.Week, weekAlert!.Window);
        Assert.Equal("Claude · haftalık limitin %5'i kaldı", weekAlert.Message);
        alerts.Dismiss(T0.AddMinutes(10).AddSeconds(1));

        // 5 saatlik sıfırlanır; haftalık hâlâ sıfırlanmadığı için tekrar düşük uyarısı üretmez.
        var fiveResetAlert = alerts.Current(fiveReset);
        Assert.NotNull(fiveResetAlert);
        Assert.Equal(LimitWindowKind.FiveHour, fiveResetAlert!.Window);
        Assert.Equal(LimitAlertKind.Reset, fiveResetAlert.Kind);
        alerts.Dismiss(fiveReset.AddSeconds(1));

        Assert.Null(alerts.Update(Limits("Claude", 0, fiveReset.AddHours(5), 96, weekReset), fiveReset.AddMinutes(1)));
    }

    [Fact]
    public void BothWindowsAlertingTogether_QueuesSecondAlertUntilFirstDismissedOrExpired()
    {
        var alerts = new LimitAlerts();
        var first = alerts.Update(Limits("Codex", 93, T0.AddHours(2), 96, T0.AddDays(3)), T0);
        Assert.NotNull(first);
        Assert.Equal(LimitWindowKind.FiveHour, first!.Window);

        // İlk uyarı tıklamayla kapatılınca sıradaki haftalık uyarı açılır.
        alerts.Dismiss(T0.AddSeconds(2));
        var second = alerts.Current(T0.AddSeconds(2));
        Assert.NotNull(second);
        Assert.Equal(LimitWindowKind.Week, second!.Window);
        Assert.Equal("Codex · haftalık limitin %4'ü kaldı", second.Message);

        alerts.Dismiss(T0.AddSeconds(3));
        Assert.Null(alerts.Current(T0.AddSeconds(3)));
    }

    [Fact]
    public void ExpiredWindowOnFirstObservation_DoesNotAlert()
    {
        var alerts = new LimitAlerts();
        Assert.Null(alerts.Update(Limits("Claude", 95, T0.AddMinutes(-1)), T0));
        Assert.Null(alerts.Current(T0.AddSeconds(1)));
    }

    [Fact]
    public void MultipleSources_AreTrackedIndependently_AndCaseInsensitively()
    {
        var alerts = new LimitAlerts();
        var claude = alerts.Update(Limits("Claude", 92, T0.AddHours(2)), T0);
        Assert.NotNull(claude);
        alerts.Dismiss(T0.AddSeconds(1));

        // Büyük/küçük harf farkı aynı kaynak sayılır -> tekrar uyarmaz.
        Assert.Null(alerts.Update(Limits("claude", 93, T0.AddHours(2)), T0.AddSeconds(2)));

        // Farklı kaynak kendi uyarısını üretir.
        var gemini = alerts.Update(Limits("Gemini", 98, T0.AddHours(2)), T0.AddSeconds(3));
        Assert.NotNull(gemini);
        Assert.Equal("Gemini", gemini!.Source);
        Assert.Equal("Gemini · 5 saatlik limitin %2'si kaldı", gemini.Message);
    }

    [Theory]
    [InlineData(0, "Claude · 5 saatlik limitin %0'ı kaldı")]
    [InlineData(1, "Claude · 5 saatlik limitin %1'i kaldı")]
    [InlineData(2, "Claude · 5 saatlik limitin %2'si kaldı")]
    [InlineData(3, "Claude · 5 saatlik limitin %3'ü kaldı")]
    [InlineData(4, "Claude · 5 saatlik limitin %4'ü kaldı")]
    [InlineData(5, "Claude · 5 saatlik limitin %5'i kaldı")]
    [InlineData(6, "Claude · 5 saatlik limitin %6'sı kaldı")]
    [InlineData(7, "Claude · 5 saatlik limitin %7'si kaldı")]
    [InlineData(8, "Claude · 5 saatlik limitin %8'i kaldı")]
    [InlineData(9, "Claude · 5 saatlik limitin %9'u kaldı")]
    public void FormatMessage_UsesProperTurkishSuffix(double remaining, string expected) =>
        Assert.Equal(expected, LimitAlert.FormatMessage("Claude", LimitWindowKind.FiveHour, LimitAlertKind.Low, remaining));

    [Fact]
    public void StateMachine_LimitAlertPriority_BelowLevelAndBattery_AboveAiAndMedia()
    {
        var m = new IslandStateMachine();
        m.SetMedia(new MediaInfo("Şarkı", "Sanatçı", true), T0);
        m.SetAi(new AiStatus("Claude", AiState.Running, "Çalışıyor", 100, T0), T0);
        m.SetLimits(Limits("Claude", 92, T0.AddHours(3)));

        // LimitAlert, Ai ve Media'nın üstünde görünür.
        var alertView = m.Current(T0);
        Assert.Equal(IslandViewKind.LimitAlert, alertView.Kind);
        Assert.NotNull(alertView.LimitAlert);
        Assert.False(alertView.Tucked);

        // Battery, LimitAlert'ün üstünde görünür.
        m.ShowBattery(85, true, T0.AddSeconds(1));
        Assert.Equal(IslandViewKind.Battery, m.Current(T0.AddSeconds(1)).Kind);

        // Level, Battery'nin de üstünde görünür.
        m.ShowLevel(LevelKind.Volume, 0.5, T0.AddSeconds(1));
        Assert.Equal(IslandViewKind.Level, m.Current(T0.AddSeconds(1)).Kind);

        // Level ve Battery bitince hâlâ süresi dolmamış LimitAlert görünür.
        Assert.Equal(IslandViewKind.LimitAlert, m.Current(T0.AddSeconds(4.5)).Kind);

        // Tıklamayla kapatılınca Ai görünümüne döner.
        m.DismissLimitAlert(T0.AddSeconds(4.5));
        Assert.Equal(IslandViewKind.Ai, m.Current(T0.AddSeconds(4.5)).Kind);
    }
}
