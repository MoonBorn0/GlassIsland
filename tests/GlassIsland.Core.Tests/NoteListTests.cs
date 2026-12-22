using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public sealed class NoteListTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("notlar").FullName;
    string NotesFile => Path.Combine(_dir, "alt", "notes.json");
    NoteList Open() => new(NotesFile);

    [Fact]
    public void NewestFirstAndDoneGoBelowOpen()
    {
        var notes = Open();
        foreach (var text in new[] { "a", "b", " c\r\nd " }) Assert.True(notes.Add(text));
        Assert.False(notes.Add(" \n"));
        Assert.Equal(new[] { "c d", "b", "a" }, notes.Items.Select(i => i.Text));
        notes.Toggle(notes.Items[1]);
        notes.Toggle(notes.Items[0]);
        Assert.Equal(new[] { "a", "c d", "b" }, notes.Items.Select(i => i.Text));
        Assert.Equal(1, notes.OpenCount);
        notes.Add("e");
        notes.Toggle(notes.Items[3]);
        Assert.Equal(new[] { "b", "e", "a", "c d" }, notes.Items.Select(i => i.Text));
        Assert.Equal(notes.Items, Open().Items);
        notes.ClearDone();
        Assert.Equal(new[] { "b", "e", "a" }, Open().Items.Select(i => i.Text));
    }

    [Fact]
    public void SameTextTwiceChangesOnlyTheChosenOne()
    {
        var notes = Open();
        notes.Add("süt");
        notes.Add("ekmek");
        notes.Add("süt");
        notes.Remove(notes.Items[2]);
        Assert.Equal(new[] { "süt", "ekmek" }, notes.Items.Select(i => i.Text));
    }

    [Fact]
    public void FullListRefusesInsteadOfDroppingOldNotes()
    {
        var notes = Open();
        for (int i = 0; i < NoteList.Max; i++) Assert.True(notes.Add("n" + i));
        Assert.False(notes.Add("fazla"));
        Assert.Equal("n0", notes.Items[^1].Text);
    }

    [Fact]
    public void UnreadableFileIsKeptAside()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(NotesFile)!);
        File.WriteAllText(NotesFile, "[{\"Text\":\"önemli\"");
        var notes = Open();
        Assert.Empty(notes.Items);
        notes.Add("yeni");
        Assert.Contains("önemli", File.ReadAllText(NotesFile + ".bozuk"));
        Assert.Equal("yeni", Assert.Single(Open().Items).Text);
        File.WriteAllText(NotesFile, "[null,{\"Text\":null},{\"Text\":\"x\"}]");
        Assert.Equal("x", Assert.Single(Open().Items).Text);
    }

    public void Dispose() => Directory.Delete(_dir, true);
}
