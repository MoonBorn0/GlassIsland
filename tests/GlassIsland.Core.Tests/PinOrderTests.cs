using System.Text;
using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class PinOrderTests
{
    static byte[] Blob(params string[] parts)
    {
        var bytes = new List<byte> { 0x00, 0x5E, 0x06 };
        // Tek baytlık kaydırma: gerçek veride dizgeler çift adreste başlamayabilir.
        foreach (var p in parts) { bytes.AddRange(new byte[] { 0x14, 0x00, 0x1F }); bytes.AddRange(Encoding.Unicode.GetBytes(p)); }
        return bytes.ToArray();
    }

    [Fact]
    public void Order_FollowsBlob_IgnoresMissing()
    {
        var blob = Blob("Microsoft.OutlookForWindows_8wekyb3d8bbwe!Microsoft.OutlookforWindows", "File Explorer.lnk",
                        "Google Chrome.lnk", "Claude_pzs8sxrjxfjjc!Claude", "Gemini.lnk");
        var keys = new[] { "Gemini.lnk", "Google Chrome.lnk", "File Explorer.lnk", "Claude_pzs8sxrjxfjjc!Claude",
                           "Microsoft.OutlookForWindows_8wekyb3d8bbwe!Microsoft.OutlookforWindows", "Unpinned.lnk" };
        Assert.Equal(new[] { "Microsoft.OutlookForWindows_8wekyb3d8bbwe!Microsoft.OutlookforWindows", "File Explorer.lnk",
                             "Google Chrome.lnk", "Claude_pzs8sxrjxfjjc!Claude", "Gemini.lnk" }, PinOrder.Order(blob, keys));
    }

    [Fact]
    public void Order_EmptyBlob() => Assert.Empty(PinOrder.Order(null, new[] { "a.lnk" }));
}

public class StorePinMatchTests
{
    [Fact]
    public void StorePin_MatchesRunningPackageWindow()
    {
        var pin = new DockApp("Claude", "Claude_pzs8sxrjxfjjc!Claude", null, @"shell:AppsFolder\Claude_pzs8sxrjxfjjc!Claude");
        var win = new DockApp("Claude", "com.squirrel.claude", @"C:\Program Files\WindowsApps\Claude_1.2.0.0_x64__pzs8sxrjxfjjc\app\claude.exe");
        var other = new DockApp("Chrome", null, @"C:\Program Files\Google\Chrome\Application\chrome.exe");
        var groups = DockModel.Group(new[] { pin }, new[] { (win, (nint)1), (win, (nint)2), (other, (nint)3) }, []);
        Assert.Equal(2, groups.Length);
        Assert.Equal(new nint[] { 1, 2 }, groups[0].Windows);
        Assert.Equal("Chrome", groups[1].App.Name);
    }

    [Theory]
    [InlineData("Claude_pzs8sxrjxfjjc!Claude", "Claude", "pzs8sxrjxfjjc")]
    [InlineData("Microsoft.GamingApp_8wekyb3d8bbwe!Microsoft.Xbox.App", "Microsoft.GamingApp", "8wekyb3d8bbwe")]
    public void PackageFolder_Parses(string id, string name, string hash) =>
        Assert.Equal((name, hash), DockModel.PackageFolder(id));

    [Fact]
    public void PackageFolder_NotStore() => Assert.Null(DockModel.PackageFolder("chrome.exe"));
}
