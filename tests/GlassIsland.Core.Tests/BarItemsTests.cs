using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class BarItemsTests
{
    static readonly DateTime Now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);
    static readonly BarItem[] All = [.. BarItems.Pages, .. BarItems.Events, .. BarItems.Dock, .. BarItems.Side];

    static AppSettings Without(params string[] items)
    {
        var s = new AppSettings { Dock = true };
        foreach (var item in items) s.Show(item, false);
        return s;
    }

    [Fact]
    public void EverythingIsShownByDefault_AndKeysAreUnique()
    {
        Assert.All(All, i => Assert.True(new AppSettings().Shows(i.Key)));
        Assert.Equal(All.Length, All.Select(i => i.Key).Distinct().Count());
        Assert.Equal(Enum.GetValues<IslandPage>().Select(BarItems.Key), BarItems.Pages.Select(p => p.Key));
        Assert.All(All, i => Assert.True(Lang.EnglishTexts.ContainsKey(i.Name), i.Name));
    }

    [Fact]
    public void RemoveAndAddBack_RoundTrips()
    {
        var s = Without(BarItems.Clock, BarItems.Files, BarItems.Clock);
        Assert.False(s.Shows(BarItems.Clock));
        Assert.True(s.Shows(BarItems.Search));
        s.Show(BarItems.Clock, true);
        Assert.Equal(BarItems.Files, s.Removed);
        s.Show(BarItems.Files, true);
        Assert.Equal(new AppSettings { Dock = true }, s);
    }

    [Fact]
    public void AiKeepsRunning_WhileAnyBarUsesIt()
    {
        Assert.True(Without(BarItems.Key(IslandPage.Ai)).UsesAi());
        Assert.False(Without(BarItems.Key(IslandPage.Ai), BarItems.Badges).UsesAi());
        var noDock = Without(BarItems.Key(IslandPage.Ai));
        noDock.Dock = false;
        Assert.False(noDock.UsesAi());
    }

    [Fact]
    public void CalendarKeepsRunning_ForTheSidebar()
    {
        var s = Without(BarItems.Key(IslandPage.Calendar));
        Assert.True(s.UsesCalendar());
        s.SidePanel = false;
        Assert.False(s.UsesCalendar());
    }

    [Fact]
    public void IslandOff_StopsItsPagesAndEvents()
    {
        var s = new AppSettings { Island = false };
        Assert.All(Enum.GetValues<IslandPage>(), p => Assert.False(s.Uses(p)));
        Assert.False(s.UsesEvent(BarItems.Level));
        Assert.False(s.UsesClipboard());
    }

    [Fact]
    public void SidebarWithoutTabs_IsOff() =>
        Assert.False(Without(BarItems.Projects, BarItems.Files, BarItems.Today).UsesSide());

    [Fact]
    public void PanelSkipsRemovedPages()
    {
        IslandPage[] pages = [IslandPage.Controls, IslandPage.Notes];
        Assert.Equal(IslandPage.Controls, IslandLayout.PageFor(IslandViewKind.Media, IslandPage.Media, pages));
        Assert.Equal(IslandPage.Notes, IslandLayout.PageFor(IslandViewKind.Ai, IslandPage.Notes, pages));
        Assert.Equal(IslandPage.Notes, IslandLayout.StepPage(IslandPage.Controls, 1, false, pages));
        Assert.Equal(IslandPage.Notes, IslandLayout.StepPage(IslandPage.Notes, 1, false, pages));
        Assert.Equal(4, IslandLayout.MainPages(4));
        Assert.Equal(3, IslandLayout.MainPages(5));
    }

    [Fact]
    public void HiddenAi_StaysOffTheIsland_ButFeedsBadges()
    {
        var m = new IslandStateMachine { ShowAi = false };
        m.SetAi(new AiStatus("Claude", AiState.Waiting, "", null, Now), Now);
        m.SetLimits(new SourceLimits("Claude", new(99, Now.AddHours(1)), null, Now));
        var view = m.Current(Now);
        Assert.Equal(IslandViewKind.Idle, view.Kind);
        Assert.Empty(view.Limits!);
        Assert.Single(m.AiStatuses(Now));
        m.ClearAi();
        Assert.Empty(m.AiStatuses(Now));
    }

    [Fact]
    public async Task HidingAi_ReleasesWaitingPermissions()
    {
        var m = new IslandStateMachine();
        Assert.True(PermissionRequest.TryParse("Claude", """{"hook_event_name":"PermissionRequest","session_id":"s","tool_name":"Bash","tool_input":{"command":"dir"}}""", out var request));
        var ticket = m.Permissions.Add(request, Now);
        m.ShowAi = false;
        Assert.Equal(PermissionAnswer.None, await ticket.Answered.WaitAsync(TimeSpan.FromSeconds(1)));
    }

    sealed class Probe(List<string> log) : IDisposable { public void Dispose() => log.Add("dispose"); }

    [Fact]
    public void ServiceSwitch_StartsAndStopsOnDemand()
    {
        bool wanted = false;
        var log = new List<string>();
        var service = new ServiceSwitch(() => wanted, () => { log.Add("start"); return new Probe(log); }, () => log.Add("clear"));
        service.Sync();
        Assert.Empty(log);
        wanted = true;
        service.Sync();
        service.Sync();
        wanted = false;
        service.Sync();
        service.Sync();
        Assert.Equal(["start", "dispose", "clear"], log);
        wanted = true;
        service.Sync();
        service.Dispose();
        Assert.Equal(["start", "dispose", "clear", "start", "dispose"], log);
        Assert.False(service.Running);
    }
}
