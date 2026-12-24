using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public sealed class WatchedFilesTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "glassisland-test-" + Guid.NewGuid().ToString("N"));
    static readonly TimeSpan LongScan = TimeSpan.FromHours(1);
    static readonly DateTime T0 = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    static IReadOnlyCollection<FileInfo> WaitUntil(WatchedFiles w, Func<IReadOnlyCollection<FileInfo>, bool> ready)
    {
        var deadline = Environment.TickCount64 + 5000;
        IReadOnlyCollection<FileInfo> list;
        do
        {
            list = w.List(T0.AddSeconds(1));
            if (ready(list)) return list;
            Thread.Sleep(25);
        } while (Environment.TickCount64 < deadline);
        return list;
    }

    [Fact]
    public void ExistingFile_Listed()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "a.jsonl"), "{}");
        using var w = new WatchedFiles(_root, "*.jsonl", LongScan);
        Assert.Equal("a.jsonl", Assert.Single(w.List(T0)).Name);
    }

    [Fact]
    public void AppendedFile_GetsNewerLastWriteTimeUtc()
    {
        Directory.CreateDirectory(_root);
        var path = Path.Combine(_root, "a.jsonl");
        File.WriteAllText(path, "1\n");
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-5));
        using var w = new WatchedFiles(_root, "*.jsonl", LongScan);
        var before = Assert.Single(w.List(T0)).LastWriteTimeUtc;

        File.AppendAllText(path, "2\n");
        var list = WaitUntil(w, l => l.Count == 1 && l.First().LastWriteTimeUtc > before);
        Assert.True(Assert.Single(list).LastWriteTimeUtc > before);
    }

    [Fact]
    public void NewFileInNewSubfolder_Appears()
    {
        Directory.CreateDirectory(_root);
        using var w = new WatchedFiles(_root, "*.jsonl", LongScan);
        Assert.Empty(w.List(T0));

        var sub = Path.Combine(_root, "sub");
        Directory.CreateDirectory(sub);
        File.WriteAllText(Path.Combine(sub, "b.jsonl"), "{}");
        var list = WaitUntil(w, l => l.Any(f => f.Name == "b.jsonl"));
        Assert.Equal("b.jsonl", Assert.Single(list).Name);
    }

    [Fact]
    public void DeletedFile_Disappears()
    {
        Directory.CreateDirectory(_root);
        var path = Path.Combine(_root, "a.jsonl");
        File.WriteAllText(path, "{}");
        using var w = new WatchedFiles(_root, "*.jsonl", LongScan);
        Assert.Single(w.List(T0));

        File.Delete(path);
        var list = WaitUntil(w, l => l.Count == 0);
        Assert.Empty(list);
    }

    [Fact]
    public void MissingRoot_EmptyThenWorksAfterCreated()
    {
        using var w = new WatchedFiles(_root, "*.jsonl", LongScan);
        Assert.Empty(w.List(T0));

        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "a.jsonl"), "{}");
        Assert.Equal("a.jsonl", Assert.Single(w.List(T0.AddSeconds(1))).Name);

        File.WriteAllText(Path.Combine(_root, "b.jsonl"), "{}");
        var list = WaitUntil(w, l => l.Count == 2);
        Assert.Equal(2, list.Count);
    }

    [Fact]
    public void OtherExtensions_Ignored()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "a.jsonl"), "{}");
        File.WriteAllText(Path.Combine(_root, "note.txt"), "hi");
        using var w = new WatchedFiles(_root, "*.jsonl", LongScan);
        Assert.Equal("a.jsonl", Assert.Single(w.List(T0)).Name);

        File.WriteAllText(Path.Combine(_root, "other.json"), "{}");
        File.WriteAllText(Path.Combine(_root, "b.jsonl"), "{}");
        var list = WaitUntil(w, l => l.Any(f => f.Name == "b.jsonl"));
        Assert.Equal(new[] { "a.jsonl", "b.jsonl" }, list.Select(f => f.Name).OrderBy(n => n));
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
