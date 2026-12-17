using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class UsageLimitsTests
{
    static readonly DateTime T0 = new(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Limits_AttachedToEveryView_SortedBySource()
    {
        var m = new IslandStateMachine();
        m.SetLimits(new SourceLimits("Codex", new LimitWindow(7, T0.AddHours(3)), new LimitWindow(23, T0.AddDays(5)), T0));
        m.SetLimits(new SourceLimits("Claude", new LimitWindow(49, T0.AddHours(1)), null, T0));
        var idle = m.Current(T0);
        Assert.Equal(IslandViewKind.Idle, idle.Kind);
        Assert.Equal(new[] { "Claude", "Codex" }, idle.Limits!.Select(l => l.Source));
        m.SetAi(new AiStatus("Codex", AiState.Running, "", null, T0));
        Assert.Equal(2, m.Current(T0).Limits!.Count);
    }

    [Fact]
    public void ExpiredWindows_Drop()
    {
        var m = new IslandStateMachine();
        m.SetLimits(new SourceLimits("Codex", new LimitWindow(7, T0.AddHours(3)), new LimitWindow(23, T0.AddDays(5)), T0));
        m.SetLimits(new SourceLimits("Claude", new LimitWindow(49, T0.AddHours(1)), null, T0));
        var v = m.Current(T0.AddHours(4));
        var codex = Assert.Single(v.Limits!);
        Assert.Equal("Codex", codex.Source);
        Assert.Null(codex.FiveHour);
        Assert.Equal(23, codex.Primary!.UsedPercent);
    }

    [Fact]
    public void SetLimits_ReplacesSameSource()
    {
        var m = new IslandStateMachine();
        m.SetLimits(new SourceLimits("codex", new LimitWindow(7, T0.AddHours(3)), null, T0));
        m.SetLimits(new SourceLimits("Codex", new LimitWindow(9, T0.AddHours(3)), null, T0));
        Assert.Equal(9, Assert.Single(m.Current(T0).Limits!).FiveHour!.UsedPercent);
    }

    [Theory]
    [InlineData(0.5, "1 dk'dan az")]
    [InlineData(45, "45 dk")]
    [InlineData(180, "3 sa")]
    [InlineData(192, "3 sa 12 dk")]
    [InlineData(2 * 1440 + 240, "2 gün 4 sa")]
    [InlineData(1440, "1 gün")]
    public void Remaining_Format(double minutes, string expected) =>
        Assert.Equal(expected, LimitFormatter.Remaining(T0.AddMinutes(minutes), T0));

    [Fact]
    public void Summary_And_Percent()
    {
        var l = new SourceLimits("Claude", new LimitWindow(48.6, T0.AddMinutes(192)), new LimitWindow(12.2, T0.AddDays(3)), T0);
        Assert.Equal("5 sa %49 (3 sa 12 dk) · Hafta %12", LimitFormatter.Summary(l, T0));
        Assert.Equal("%0", LimitFormatter.Percent(-3));
        Assert.Equal("%104", LimitFormatter.Percent(104.2));
    }

    [Theory]
    [InlineData(20, 80)]
    [InlineData(104, 0)]
    [InlineData(-5, 100)]
    public void Remaining(double used, double remaining) =>
        Assert.Equal(remaining, new LimitWindow(used, T0).RemainingPercent);
}
