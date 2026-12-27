using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class DoNotDisturbTests
{
    static readonly DateTime T0 = new(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void AppSettings_DoNotDisturb_DefaultsFalse_AndPersists()
    {
        var dir = Path.Combine(Path.GetTempPath(), "GlassIslandTests_" + Guid.NewGuid().ToString("N"));
        try
        {
            var path = Path.Combine(dir, "settings.json");
            var s = new AppSettings();
            Assert.False(s.DoNotDisturb);

            s.DoNotDisturb = true;
            s.Save(path);

            var loaded = AppSettings.Load(path);
            Assert.True(loaded.DoNotDisturb);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void DoNotDisturb_KeepsMediaAndAiTucked_EvenOnNewEvents()
    {
        var m = new IslandStateMachine { DoNotDisturb = true };

        m.SetMedia(new MediaInfo("Parça", "Sanatçı", true), T0);
        var mediaView = m.Current(T0);
        Assert.Equal(IslandViewKind.Media, mediaView.Kind);
        Assert.True(mediaView.Tucked);

        // Tüm AI durumları (çalışıyor, onay bekliyor, bitti, hata) kendiliğinden açılmaz.
        foreach (var state in new[] { AiState.Running, AiState.Waiting, AiState.Done, AiState.Error })
        {
            m.SetAi(new AiStatus("Claude", state, "Durum", 500, T0), T0);
            var aiView = m.Current(T0);
            Assert.Equal(IslandViewKind.Ai, aiView.Kind);
            Assert.True(aiView.Tucked);
        }

        // Dock rozetleri için AiStatuses hâlâ canlı durumları döndürür.
        Assert.Single(m.AiStatuses(T0));
    }

    [Fact]
    public void DoNotDisturb_StillShowsLevelAndBattery()
    {
        var m = new IslandStateMachine { DoNotDisturb = true };
        m.SetAi(new AiStatus("Claude", AiState.Running, "", 100, T0), T0);

        m.ShowLevel(LevelKind.Volume, 0.6, T0);
        var vol = m.Current(T0);
        Assert.Equal(IslandViewKind.Level, vol.Kind);
        Assert.False(vol.Tucked);

        m.ShowLevel(LevelKind.Brightness, 0.4, T0.AddSeconds(3));
        var bright = m.Current(T0.AddSeconds(3));
        Assert.Equal(IslandViewKind.Level, bright.Kind);
        Assert.False(bright.Tucked);

        m.ShowBattery(70, true, T0.AddSeconds(6));
        var bat = m.Current(T0.AddSeconds(6));
        Assert.Equal(IslandViewKind.Battery, bat.Kind);
        Assert.False(bat.Tucked);
    }

    [Fact]
    public void DoNotDisturb_SuppressesLimitAlerts_AndDoesNotReplayWhenDisabled()
    {
        var m = new IslandStateMachine { DoNotDisturb = true };
        var resetAt = T0.AddHours(1);

        // Rahatsız etme açıkken limit %10 altına düşerse uyarı gösterilmez.
        m.SetLimits(new SourceLimits("Claude", new LimitWindow(93, resetAt), null, T0));
        Assert.Equal(IslandViewKind.Idle, m.Current(T0).Kind);

        // Rahatsız etme açıkken pencere sıfırlanırsa da uyarı gösterilmez.
        Assert.Equal(IslandViewKind.Idle, m.Current(resetAt).Kind);

        // Rahatsız etme kapatılınca geçmişte bastırılmış uyarılar birikmiş gibi açılmaz.
        m.DoNotDisturb = false;
        Assert.Equal(IslandViewKind.Idle, m.Current(resetAt.AddSeconds(1)).Kind);
    }

    [Fact]
    public void EnablingDoNotDisturb_ClearsActiveLimitAlert()
    {
        var m = new IslandStateMachine();
        m.SetLimits(new SourceLimits("Claude", new LimitWindow(92, T0.AddHours(2)), null, T0));
        Assert.Equal(IslandViewKind.LimitAlert, m.Current(T0).Kind);

        m.DoNotDisturb = true;
        Assert.Equal(IslandViewKind.Idle, m.Current(T0.AddSeconds(1)).Kind);
    }

    [Fact]
    public void TurningOffDoNotDisturb_DoesNotRetroactivelyPeekOldMedia()
    {
        var m = new IslandStateMachine { DoNotDisturb = true };
        m.SetMedia(new MediaInfo("Parça", "Sanatçı", true), T0);
        Assert.True(m.Current(T0).Tucked);

        m.DoNotDisturb = false;
        Assert.True(m.Current(T0.AddSeconds(1)).Tucked);
    }

    [Fact]
    public void CountdownIsSilentVisibleDuringDndAndTimerHidesOnlyNonSoon()
    {
        var m = new IslandStateMachine { DoNotDisturb = true };
        var later = new Countdown("Sınav", "yarın", false);
        m.SetCountdown(later);
        Assert.Equal(later, m.Current(T0).Countdown);
        m.Timer.StartCountdown(TimeSpan.FromMinutes(5), T0);
        Assert.Null(m.Current(T0).Countdown);
        var soon = new Countdown("Ders", "30 dk", true);
        m.SetCountdown(soon);
        Assert.Equal(soon, m.Current(T0).Countdown);
    }

    [Fact]
    public void NonSoonCountdownHidesForDownloadAndWorkToo()
    {
        var m = new IslandStateMachine();
        m.SetCountdown(new Countdown("Sınav", "yarın", false));
        m.SetDownload(new DownloadInfo("dosya.zip", 100, 10, false), T0);
        Assert.Null(m.Current(T0).Countdown);
        m.SetDownload(null, T0.AddSeconds(1));
        var work = new AiSession("Claude", "one", "proje", AiState.Running, T0,
            Progress: new AiProgress(Array.Empty<AiStep>(), AiActivity.Reading, T0));
        m.Sessions.Update("Claude", [work], T0);
        Assert.NotNull(m.Current(T0).Work);
        Assert.Null(m.Current(T0).Countdown);
    }
}
