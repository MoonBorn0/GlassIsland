using GlassIsland.Core;
using Xunit;

namespace GlassIsland.Core.Tests;

public class DockModelTests
{
    [Fact]
    public void PinsLeadAndSurvivingAppsKeepFirstSeenOrder()
    {
        DockApp a = new("A", null, "A.EXE", "a.lnk"), b = new("B", "Store!B", null, "b.lnk");
        DockApp c = new("C", null, "c"), d = new("D", null, "d"), e = new("E", null, "e");
        var groups = DockModel.Group([b, a], [(e, 5), (c, 3), (d, 4), (new("A", null, "a.exe"), 2),
            (new("B", "Store!B", "host"), 6), (a, 1)], ["d", "gone", "c"]);
        Assert.Equal(["Store!B", "a.exe", "d", "c", "e"], groups.Select(g => g.App.Id).ToArray());
        Assert.Equal(new nint[] { 2, 1 }, groups[1].Windows);
        Assert.Single(groups[0].Windows);
    }

    [Fact]
    public void SharedHostRespectsExplicitIdsAndKeepsIdlePin()
    {
        DockApp pin = new("Web", "web", "browser", "web.lnk");
        var groups = DockModel.Group([pin], [(new("Other", "other", "browser"), 1),
            (new("Another", "another", "browser"), 2)], []);
        Assert.Equal(3, groups.Length);
        Assert.Empty(groups[0].Windows);
    }

    [Fact]
    public void BrowserPinDoesNotStealAnExactWebAppMatch()
    {
        DockApp browser = new("Browser", null, "browser", "browser.lnk");
        DockApp web = new("Web", "web", "browser", "web.lnk");
        var groups = DockModel.Group([browser, web], [(new("Web", "web", "browser"), 11),
            (new("Browser", "default", "browser"), 12)], []);
        Assert.Equal(2, groups.Length);
        Assert.Equal((nint)12, Assert.Single(groups[0].Windows));
        Assert.Equal((nint)11, Assert.Single(groups[1].Windows));
    }

    [Fact]
    public void UniqueExeMatchesPinWithoutAppId()
    {
        var groups = DockModel.Group([new("App", null, "APP", "app.lnk")],
            [(new("Window", "id", "app"), 42)], []);
        Assert.Single(Assert.Single(groups).Windows);
    }

    [Theory]
    [InlineData(false, false, 0, -1, DockAction.Launch, -1)]
    [InlineData(true, true, 1, 0, DockAction.Minimize, 0)]
    [InlineData(true, false, 3, 2, DockAction.Activate, 0)]
    [InlineData(true, true, 3, -1, DockAction.CycleNext, 1)]
    [InlineData(true, true, 3, 1, DockAction.CycleNext, 2)]
    [InlineData(true, true, 3, 2, DockAction.CycleNext, 0)]
    public void Click(bool running, bool active, int count, int last, DockAction action, int target)
        => Assert.Equal((action, target), DockModel.Decide(running, active, count, last));
}
