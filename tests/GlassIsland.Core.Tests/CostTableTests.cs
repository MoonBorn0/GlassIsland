using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class CostTableTests
{
    static readonly DateTime Now = new(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Build_MergesSortsAndTotals()
    {
        var limits = new[] { new SourceLimits("Codex", new LimitWindow(20, Now.AddHours(2)), null, Now),
                             new SourceLimits("Claude", null, new LimitWindow(78, Now.AddDays(2)), Now) };
        var usage = new[] { new SourceUsage("Claude", new(1000, 1.5m), new(5000, 7m), new(9000, 12m), Now),
                            new SourceUsage("Gemini", new(0, null), new(300, null), new(400, null), Now),
                            new SourceUsage("Other", new(0, null), new(0, null), new(0, null), Now) };
        var t = CostTable.Build(limits, usage, UsagePeriod.Week);
        Assert.Equal(new[] { "Claude", "Codex", "Gemini" }, t.Rows.Select(r => r.Source));
        Assert.Equal(22, t.Rows[0].RemainingPercent);
        Assert.Equal(5000, t.Rows[0].Tokens);
        Assert.Equal(0, t.Rows[1].Tokens);
        Assert.Null(t.Rows[2].Limit);
        Assert.Equal(5300, t.TotalTokens);
        Assert.Equal(7m, t.TotalCostUsd);
    }

    [Fact]
    public void Build_TodayDropsIdleSourcesWithoutLimits()
    {
        var usage = new[] { new SourceUsage("Gemini", new(0, null), new(300, null), new(400, null), Now) };
        var t = CostTable.Build(null, usage, UsagePeriod.Today);
        Assert.Empty(t.Rows);
        Assert.Null(t.TotalCostUsd);
    }
}
