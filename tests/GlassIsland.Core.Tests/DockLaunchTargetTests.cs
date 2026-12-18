using GlassIsland.Core;
using Xunit;

namespace GlassIsland.Core.Tests;

public class DockLaunchTargetTests
{
    const string Windows = @"C:\Windows";
    static readonly (string Id, string? Exe)[] Catalog =
    [
        (@"{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}\Steam\steam.exe", @"C:\Program Files (x86)\Steam\steam.exe"),
        ("MSTeams_8wekyb3d8bbwe!MSTeams", null),
        (@"{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\notepad.exe", @"C:\Windows\System32\notepad.exe"),
        ("Chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe"),
    ];

    [Fact]
    public void Helper_process_with_unknown_id_opens_the_app_in_a_parent_folder()
    {
        var steam = new DockApp("Steam Client WebHelper", "Valve.Steam.Client",
            @"C:\Program Files (x86)\Steam\bin\cef\cef.win64\steamwebhelper.exe");
        Assert.Equal(@"shell:AppsFolder\{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}\Steam\steam.exe",
            DockModel.LaunchTarget(steam, Catalog, Windows));
    }

    [Fact]
    public void Known_id_is_used_as_is()
    {
        var teams = new DockApp("Teams", "MSTeams_8wekyb3d8bbwe!MSTeams", null);
        Assert.Equal(@"shell:AppsFolder\MSTeams_8wekyb3d8bbwe!MSTeams", DockModel.LaunchTarget(teams, Catalog, Windows));
    }

    [Fact]
    public void Exact_exe_match_wins()
    {
        var chrome = new DockApp("Chrome", "Chrome.Window.Id", @"C:\Program Files\Google\Chrome\Application\chrome.exe");
        Assert.Equal(@"shell:AppsFolder\Chrome", DockModel.LaunchTarget(chrome, Catalog, Windows));
    }

    [Fact]
    public void Windows_folder_and_shared_roots_do_not_match_unrelated_apps()
    {
        var tool = new DockApp("Tool", "Some.Id", @"C:\Windows\System32\drivers\tool.exe");
        Assert.Null(DockModel.LaunchTarget(tool, Catalog, Windows));
        var other = new DockApp("Other", "Other.Id", @"C:\Program Files (x86)\Other\other.exe");
        Assert.Null(DockModel.LaunchTarget(other, Catalog, Windows));
    }

    [Fact]
    public void Unreadable_catalog_keeps_the_old_behaviour()
    {
        var steam = new DockApp("Steam", "Valve.Steam.Client", @"C:\Steam\bin\steamwebhelper.exe");
        Assert.Equal(@"shell:AppsFolder\Valve.Steam.Client", DockModel.LaunchTarget(steam, [], Windows));
    }
}
