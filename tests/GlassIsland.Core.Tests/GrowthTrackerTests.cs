using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class GrowthTrackerTests
{
    static readonly DateTime T0 = new(2026, 12, 22, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void OldFile_BecomesActiveOnlyWhenItGrows()
    {
        var t = new GrowthTracker(TimeSpan.FromMinutes(2));
        Assert.False(t.IsActive("a", 100, isNew: false, T0));
        Assert.False(t.IsActive("a", 100, isNew: false, T0.AddSeconds(2)));
        Assert.True(t.IsActive("a", 150, isNew: false, T0.AddSeconds(4)));
        Assert.True(t.IsActive("a", 150, isNew: false, T0.AddSeconds(60)));
        Assert.False(t.IsActive("a", 150, isNew: false, T0.AddSeconds(125)));
        Assert.True(t.IsActive("a", 160, isNew: false, T0.AddMinutes(10)));
    }

    [Fact]
    public void NewFile_IsActiveAtFirstSight()
    {
        var t = new GrowthTracker(TimeSpan.FromMinutes(2));
        Assert.True(t.IsActive("a", 100, isNew: true, T0));
        Assert.False(t.IsActive("a", 100, isNew: true, T0.AddMinutes(3)));
    }
}
