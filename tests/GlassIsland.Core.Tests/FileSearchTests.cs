using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class FileSearchTests
{
    const string Root = @"C:\Users\Ali";
    static readonly DateTime Day = new(2026, 12, 1);

    [Fact]
    public void QueryTextCannotEscapeTheStatement()
    {
        var sql = FileSearch.Sql("ders\"') OR 1=1 --not", @"C:\Users\O'Neil");
        Assert.Contains("'\"ders*\" AND \"OR*\" AND \"1*\" AND \"1*\" AND \"not*\"'", sql);
        Assert.Contains("SCOPE='file:C:/Users/O''Neil'", sql);
        Assert.Null(FileSearch.Sql("a", Root));
        Assert.Null(FileSearch.Sql(" ' - ", Root));
    }

    [Theory]
    [InlineData("file:C:/Users/Ali/a b.pdf", @"C:\Users\Ali\a b.pdf")]
    [InlineData("file:", null)]
    [InlineData("mapi://x", null)]
    [InlineData(null, null)]
    public void Urls(string? url, string? path) => Assert.Equal(path, FileSearch.PathOf(url));

    [Fact]
    public void BestNameThenNewestAndNoBuildFolders()
    {
        var files = new FoundFile[]
        {
            new($@"{Root}\proje\node_modules\not\notlar.md", Day.AddDays(9)),
            new($@"{Root}\proje\.git\notlar", Day.AddDays(9)),
            new($@"{Root}\Desktop\Ders notlar.docx", Day.AddDays(5)),
            new($@"{Root}\Desktop\notlar.txt", Day),
            new($@"{Root}\Documents\notlar.txt", Day.AddDays(1)),
        };
        Assert.Equal(new[] { @"Documents\notlar.txt", @"Desktop\notlar.txt", @"Desktop\Ders notlar.docx" },
            FileSearch.Rank(files, "notlar", Root, 8).Select(f => f.Path[(Root.Length + 1)..]));
    }

    [Fact]
    public void FolderText()
    {
        Assert.Equal("Desktop › Ders", FileSearch.Folder($@"{Root}\Desktop\Ders\a.pdf", Root));
        Assert.Equal("D:", FileSearch.Folder(@"D:\a.pdf", Root));
    }

    [Fact]
    public void LateResultsKeepTheBestOfBoth()
    {
        LauncherItem Item(string id, LauncherItemKind kind) => new(id, id, kind);
        var apps = Enumerable.Range(0, 8).Select(i => Item("a" + i, LauncherItemKind.App)).ToArray();
        var files = Enumerable.Range(0, 6).Select(i => Item("f" + i, LauncherItemKind.File)).ToArray();
        Assert.Equal("a0 a1 a2 a3 f0 f1 f2 f3", Ids(LauncherSearch.Combine(apps, files, 8)));
        Assert.Equal("a0 a1 f0 f1 f2 f3 f4 f5", Ids(LauncherSearch.Combine(apps[..2], files, 8)));
        Assert.Equal("a0 a1 a2 a3 a4 a5 a6 f0", Ids(LauncherSearch.Combine(apps, files[..1], 8)));
        Assert.Equal("x a0 a1 a2 a3 a4 a5 a6", Ids(LauncherSearch.Combine(apps, [Item("x", LauncherItemKind.Answer)], 8)));
        static string Ids(IEnumerable<LauncherItem> items) => string.Join(" ", items.Select(i => i.Id));
    }
}
