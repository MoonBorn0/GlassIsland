using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public sealed class WorkspaceTests : IDisposable
{
    readonly string _file = Path.Combine(Path.GetTempPath(), "gi-" + Guid.NewGuid().ToString("N") + ".json");
    public void Dispose() => File.Delete(_file);

    static WorkspaceWindow Window(double x = 0, double y = 0, double w = 0.5, double h = 1) => new("Chrome", "Chrome", null, "", x, y, w, h, false);

    [Fact]
    public void SaveReplaceRenameRemoveAndReload()
    {
        var list = new WorkspaceList(_file);
        int changed = 0;
        list.Changed += () => changed++;
        Assert.False(list.Save("  ", [Window()]));
        Assert.False(list.Save("Ders", []));
        Assert.True(list.Save(" Ders ", [Window()]));
        Assert.True(list.Save("ders", [Window(), Window(0.5)]));
        Assert.True(list.Save("Kod", [Window()]));
        Assert.False(list.Rename("Kod", "DERS"));
        Assert.True(list.Rename("Kod", "kod"));
        Assert.Equal(4, changed);

        var again = new WorkspaceList(_file);
        Assert.Equal(new[] { "ders", "kod" }, again.Items.Select(w => w.Name));
        Assert.Equal(2, again.Find("Ders")!.Windows.Count);
        again.Remove("ders");
        Assert.Single(new WorkspaceList(_file).Items);
    }

    [Theory]
    [InlineData("bozuk")]
    [InlineData("[null,{\"Name\":\"x\",\"Windows\":null},{\"Name\":\"y\",\"Windows\":[null]}]")]
    public void BrokenFileIsIgnored(string json)
    {
        File.WriteAllText(_file, json);
        Assert.Empty(new WorkspaceList(_file).Items);
    }

    [Fact]
    public void PlacesByRatioAndStaysOnTheScreen()
    {
        var work = (Left: -1920, Top: 0, Width: 1920, Height: 1000);
        Assert.Equal((-960, 0, 960, 1000), Window(0.5).Place(work));
        Assert.Equal((-1927, 0, 974, 1007), Window(-7 / 1920.0, 0, 974 / 1920.0, 1.007).Place(work)); // görünmez kenarlar
        var (x, y, w, h) = Window(3, 3, 5, 5).Place(work);
        Assert.True(x >= -1936 && y >= 0 && x + w <= 16 && y + h <= 1016);
    }
}
