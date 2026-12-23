using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public sealed class SideStoreTests : IDisposable
{
    readonly string _folder = Path.Combine(Path.GetTempPath(), "side-" + Guid.NewGuid().ToString("N"));
    string FilePath => Path.Combine(_folder, "side.json");
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }

    [Fact]
    public void KeepsEverythingBetweenRuns()
    {
        var store = new SideStore(FilePath);
        int changed = 0;
        store.Changed += () => changed++;
        store.Update(d =>
        {
            d.ProjectRoots.Add(@"C:\Projeler");
            d.Lessons.Add(new("Fizik", DayOfWeek.Monday, new(9, 0), new(10, 30), "B204"));
            d.Exams.Add(new("Fizik", new(2027, 1, 12, 14, 0, 0), true));
            d.StickyNotes.Add(@"C:\Notlar\isler.md");
            d.Tab = "files";
            d.Wide = true;
        });
        var again = new SideStore(FilePath).Data;
        Assert.Equal(1, changed);
        Assert.Equal([@"C:\Projeler"], again.ProjectRoots);
        Assert.Equal([@"C:\Notlar\isler.md"], again.StickyNotes);
        Assert.Equal(store.Data.Lessons, again.Lessons);
        Assert.Equal(store.Data.Exams, again.Exams);
        Assert.Equal("files", again.Tab);
        Assert.True(again.Wide);
    }

    [Theory]
    [InlineData("""{"Lessons":null,"ProjectRoots":[null,"C:\\a"],"Exams":[{"Name":null}]}""")]
    public void NullsAreDropped(string json)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(FilePath, json);
        var data = new SideStore(FilePath).Data;
        Assert.Empty(data.Lessons);
        Assert.Empty(data.Exams);
        Assert.Equal([@"C:\a"], data.ProjectRoots);
    }

    [Fact]
    public void BrokenFileIsSetAsideBeforeSaving()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(FilePath, "{bozuk");
        var store = new SideStore(FilePath);
        store.Update(d => d.Tab = "today");
        Assert.Equal("{bozuk", File.ReadAllText(FilePath + ".bozuk"));
        Assert.Equal("today", new SideStore(FilePath).Data.Tab);
    }
}
