using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class UsageSummaryTests
{
    static readonly DateTime T0 = new(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("claude-opus-5-5", 4, 20, 0.20)]
    [InlineData("claude-opus-5-6", 4, 20, 0.20)]
    [InlineData("claude-sonnet-5-6", 2, 10, 0.10)]
    [InlineData("claude-opus-5-20261201", 5, 25, 0.50)]
    [InlineData("claude-fable-5-2", 8, 40, 0.20)]
    [InlineData("claude-fable-5", 10, 50, 1)]
    [InlineData("CLAUDE-SONNET-5-5", 2, 10, 0.10)]
    public void Prices_ByPrefix(string model, double input, double output, double read)
    {
        Assert.True(ModelPrices.TryGet(model, out var p));
        Assert.Equal((decimal)input, p!.Input);
        Assert.Equal((decimal)output, p.Output);
        Assert.Equal((decimal)read, p.CacheRead);
    }

    [Theory]
    [InlineData("gpt-6-luna")]
    [InlineData("gemini-4-neon-high")]
    [InlineData("")]
    [InlineData(null)]
    public void Prices_UnknownModel(string? model) => Assert.False(ModelPrices.TryGet(model, out _));

    [Fact]
    public void Cost_MatchesDocsWorkedExample()
    {
        // Belgedeki örnek: Opus 5.5, 10K giriş + 40K önbellek okuma + 15K çıkış = 0.348$ (oturum ücreti hariç).
        Assert.True(ModelPrices.TryGet("claude-opus-5-5", out var p));
        Assert.Equal(0.348m, p!.Cost(10_000, 15_000, 0, 0, 40_000));
        Assert.Equal(5m, p.Cost(0, 0, 1_000_000, 0, 0)); // 5 dk önbellek yazma = 1.25 x 4$
    }

    [Fact]
    public void Usage_AndSystem_AttachedToView()
    {
        var m = new IslandStateMachine();
        m.SetUsage(new SourceUsage("Codex", new(10, null), new(70, null), new(300, null), T0));
        m.SetUsage(new SourceUsage("Claude", new(5, 0.5m), new(50, 5m), new(500, 50m), T0));
        m.SetSystemStats(new SystemStats(12, 40, 6.4, 16));
        var v = m.Current(T0);
        Assert.Equal(new[] { "Claude", "Codex" }, v.Usage!.Select(u => u.Source));
        Assert.Equal(5m, v.Usage![0].For(UsagePeriod.Week).CostUsd);
        Assert.Equal(300, v.Usage![1].For(UsagePeriod.Month).Tokens);
        Assert.Equal(12, v.System!.CpuPercent);
    }

    [Fact]
    public void Formatting()
    {
        Assert.Equal("$0.84", UsageFormatter.Cost(0.8449m));
        Assert.Equal("$123", UsageFormatter.Cost(123.4m));
        Assert.Equal("7 gün", UsageFormatter.PeriodName(UsagePeriod.Week));
    }

    [Fact]
    public void Settings_RoundTripNewFields()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            new AppSettings { RingDisplay = RingDisplay.Cost, Period = UsagePeriod.Month }.Save(path);
            var s = AppSettings.Load(path);
            Assert.Equal(RingDisplay.Cost, s.RingDisplay);
            Assert.Equal(UsagePeriod.Month, s.Period);
        }
        finally { File.Delete(path); }
    }
}
