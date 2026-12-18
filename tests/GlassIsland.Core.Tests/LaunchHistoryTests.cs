using Xunit;

namespace GlassIsland.Core.Tests;

public class LaunchHistoryTests : IDisposable
{
    readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("GlassIsland-");
    string HistoryFile => Path.Combine(_directory.FullName, "history.json");
    public void Dispose() => _directory.Delete(recursive: true);

    [Fact]
    public void MissingFileStartsEmptyAndRepeatedWritesPersist()
    {
        var history = new LaunchHistory(HistoryFile);
        Assert.Empty(history.Counts);
        history.Record(@"C:\Apps\Örnek.lnk");
        history.Record(@"C:\Apps\Örnek.lnk");
        history.Record("package!App");

        var loaded = new LaunchHistory(HistoryFile);
        Assert.Equal(2, loaded.Counts[@"C:\Apps\Örnek.lnk"]);
        Assert.Equal(1, loaded.Counts["package!App"]);
        Assert.Equal(@"C:\Apps\Örnek.lnk", Assert.Single(loaded.Top(1)));
        Assert.Empty(loaded.Top(0));
        Assert.Single(_directory.GetFiles());
    }

    [Fact]
    public void MostRecentBreaksFrequencyTies()
    {
        File.WriteAllText(HistoryFile, """
            {"older":{"Count":2,"LastUsed":"2025-01-01T00:00:00Z"},
             "newer":{"Count":2,"LastUsed":"2025-02-01T00:00:00Z"}}
            """);
        Assert.Equal(new[] { "newer", "older" }, new LaunchHistory(HistoryFile).Top(10));
    }

    [Theory]
    [InlineData("{bad")]
    [InlineData("null")]
    [InlineData("""{"app":null}""")]
    [InlineData("""{"app":{"Count":3}}""")]
    public void CorruptFileCanBeReplaced(string json)
    {
        File.WriteAllText(HistoryFile, json);
        var history = new LaunchHistory(HistoryFile);
        Assert.Empty(history.Counts);
        history.Record("app");
        Assert.Equal(1, new LaunchHistory(HistoryFile).Counts["app"]);
    }

    [Fact]
    public void RemovedAppIsHiddenUntilLaunchedAgain()
    {
        var history = new LaunchHistory(HistoryFile);
        history.Record("app");
        history.Record("other");
        history.Remove("app");

        var loaded = new LaunchHistory(HistoryFile);
        Assert.Equal(new[] { "other" }, loaded.Top(10));
        Assert.Contains("APP", loaded.Hidden);

        loaded.Record("app");
        var again = new LaunchHistory(HistoryFile);
        Assert.Equal(1, again.Counts["app"]);
        Assert.Empty(again.Hidden);
    }

    [Fact]
    public void RemovingDefaultSuggestionHidesIt()
    {
        new LaunchHistory(HistoryFile).Remove("default-app");
        Assert.Contains("default-app", new LaunchHistory(HistoryFile).Hidden);
    }
}
