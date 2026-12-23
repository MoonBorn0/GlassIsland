using System.ComponentModel;
using System.Text;
using System.Text.Json;
using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public sealed class StickyNotesTests : IDisposable
{
    readonly string _folder = Path.Combine(Path.GetTempPath(), "sticky-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void ParseReadsTitleItemsAndActiveThreads()
    {
        const string text = "\ufeff# Açık İşler\r\n"
            + "# İkinci Başlık\r\n"
            + "- [ ] **Önemli** `kod` işi\r\n"
            + "- [x] Bitmiş iş\r\n"
            + "- [X] Büyük X ile bitmiş\r\n"
            + "  - [ ] Girintili iş\r\n"
            + "## Active Threads\r\n"
            + "### Ada Kenar\r\n"
            + "- İlk not\r\n"
            + "- Sonraki adım (2026-12-01): eski adım\r\n"
            + "- sonraki adım (2026-12-07): güncel adım\r\n"
            + "- Ek açıklama\r\n"
            + "### Boş Konu\r\n"
            + "### Adımsız Konu\r\n"
            + "* İlk madde\r\n"
            + "* Son madde\r\n"
            + "## Tamamlananlar\r\n"
            + "### Dahil Edilmemeli\r\n"
            + "- Sonraki adım: görmezden gel\r\n"
            + "- [ ] Bölüm sonrası madde\r\n";

        var note = StickyNotes.Parse(text, "Yedek");

        Assert.Equal("Açık İşler", note.Title);
        Assert.Equal(["**Önemli** `kod` işi", "Girintili iş", "Bölüm sonrası madde"], note.Items);
        Assert.Equal(
            [
                new StickyStep("Ada Kenar", "sonraki adım (2026-12-07): güncel adım"),
                new StickyStep("Adımsız Konu", "Son madde"),
            ],
            note.Steps);
    }

    [Fact]
    public void ParseFallsBackWhenNoHeading()
    {
        var note = StickyNotes.Parse("## Alt Başlık\n- [ ] tek madde\n", "Varsayılan");

        Assert.Equal("Varsayılan", note.Title);
        Assert.Equal(["tek madde"], note.Items);
        Assert.Empty(note.Steps);
    }

    [Fact]
    public void CompleteSingleLineAndMissing()
    {
        const string text = "# Liste\n- [x] eski\n- [ ] yeni iş\n";

        var edit = StickyNotes.Complete(text, "yeni iş");

        Assert.NotNull(edit);
        Assert.Equal("- [ ] yeni iş\n", edit.Value.Old);
        Assert.Equal("- [x] yeni iş\n", edit.Value.New);
        Assert.Null(StickyNotes.Complete(text, "eski"));
        Assert.Null(StickyNotes.Complete(text, "olmayan"));
        Assert.Null(StickyNotes.Complete(text, "   "));
    }

    [Fact]
    public void CompletePreservesBomCrlfAndIndentation()
    {
        const string text = "\ufeff  - [ ] ilk \"- [ ]\" notu\r\n\t- [ ] ikinci\r\n";

        var first = StickyNotes.Complete(text, "ilk \"- [ ]\" notu");
        Assert.NotNull(first);
        Assert.Equal("\ufeff  - [ ] ilk \"- [ ]\" notu\r\n", first.Value.Old);
        Assert.Equal("\ufeff  - [x] ilk \"- [ ]\" notu\r\n", first.Value.New);

        var second = StickyNotes.Complete(text, "ikinci");
        Assert.NotNull(second);
        Assert.Equal("\t- [ ] ikinci\r\n", second.Value.Old);
        Assert.Equal("\t- [x] ikinci\r\n", second.Value.New);
    }

    [Fact]
    public void CompleteDuplicateLinesMarksOnlyFirst()
    {
        const string withHeader = "# Başlık\r\n- [ ] tekrar\r\n- [ ] tekrar\r\n";
        var edit1 = StickyNotes.Complete(withHeader, "tekrar");

        Assert.NotNull(edit1);
        Assert.Equal(withHeader.IndexOf(edit1.Value.Old, StringComparison.Ordinal), withHeader.LastIndexOf(edit1.Value.Old, StringComparison.Ordinal));
        Assert.Equal("# Başlık\r\n- [x] tekrar\r\n- [ ] tekrar\r\n", withHeader.Replace(edit1.Value.Old, edit1.Value.New));

        // Dosyanın başında üst üste gelen üç özdeş satırda bile yalnızca ilk kutu değişir.
        const string atStart = "- [ ] tekrar\n- [ ] tekrar\n- [ ] tekrar\n";
        var edit2 = StickyNotes.Complete(atStart, "tekrar");

        Assert.NotNull(edit2);
        Assert.Equal(atStart.IndexOf(edit2.Value.Old, StringComparison.Ordinal), atStart.LastIndexOf(edit2.Value.Old, StringComparison.Ordinal));
        Assert.Equal("- [x] tekrar\n- [ ] tekrar\n- [ ] tekrar\n", atStart.Replace(edit2.Value.Old, edit2.Value.New));
    }

    [Fact]
    public void FindVaultLocatesNearestRootOrNull()
    {
        var outer = Path.Combine(_folder, "kasa");
        var nestedDir = Path.Combine(outer, "300-Projects", "Pano");
        var inner = Path.Combine(outer, "ic-kasa");
        var outsideDir = Path.Combine(_folder, "disarida");
        Directory.CreateDirectory(nestedDir);
        Directory.CreateDirectory(inner);
        Directory.CreateDirectory(outsideDir);

        File.WriteAllText(Path.Combine(outer, "beyin.py"), "# kasa");
        File.WriteAllText(Path.Combine(inner, "beyin.py"), "# ic");

        Assert.Equal(Path.GetFullPath(outer), StickyNotes.FindVault(Path.Combine(nestedDir, "Acik-Isler.md")));
        Assert.Equal(Path.GetFullPath(inner), StickyNotes.FindVault(Path.Combine(inner, "not.md")));
        Assert.Null(StickyNotes.FindVault(Path.Combine(outsideDir, "not.md")));
    }

    [Fact]
    public async Task CompleteAsyncOutsideVaultChangesOnlyOneByteAndHandlesMissing()
    {
        Directory.CreateDirectory(_folder);
        var file = Path.Combine(_folder, "not.md");
        const string originalText = "\ufeff# Yapılacaklar 🎯\r\n  - [ ] Çiçekleri sula\r\n  - [ ] Çiçekleri sula\r\n";
        byte[] originalBytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(originalText);
        await File.WriteAllBytesAsync(file, originalBytes);

        var result = await StickyNotes.CompleteAsync(file, "Çiçekleri sula");

        Assert.Equal(StickyResult.Done, result);

        byte[] updatedBytes = await File.ReadAllBytesAsync(file);
        Assert.Equal(originalBytes.Length, updatedBytes.Length);

        var diffPositions = Enumerable.Range(0, originalBytes.Length)
            .Where(i => originalBytes[i] != updatedBytes[i])
            .ToList();
        Assert.Single(diffPositions);
        Assert.Equal((byte)' ', originalBytes[diffPositions[0]]);
        Assert.Equal((byte)'x', updatedBytes[diffPositions[0]]);
        Assert.Empty(Directory.GetFiles(_folder, "*.tmp"));

        Assert.Equal(StickyResult.Missing, await StickyNotes.CompleteAsync(file, "Olmayan madde"));
        Assert.Equal(updatedBytes, await File.ReadAllBytesAsync(file));
    }

    [Fact]
    public async Task CompleteAsyncOutsideVaultFailsOnInvalidUtf8AndMissingFile()
    {
        Directory.CreateDirectory(_folder);
        var badFile = Path.Combine(_folder, "bozuk.md");
        byte[] badBytes = [0xFF, 0xFE, (byte)'-', (byte)' ', (byte)'[', (byte)' ', (byte)']', (byte)' ', (byte)'a'];
        await File.WriteAllBytesAsync(badFile, badBytes);

        Assert.Equal(StickyResult.Failed, await StickyNotes.CompleteAsync(badFile, "a"));
        Assert.Equal(badBytes, await File.ReadAllBytesAsync(badFile));
        Assert.Equal(StickyResult.Failed, await StickyNotes.CompleteAsync(Path.Combine(_folder, "yok.md"), "a"));
    }

    [Fact]
    public async Task CompleteAsyncInsideVaultSendsExpectedCommandAndJsonWithoutTouchingFile()
    {
        var vault = Path.GetFullPath(Path.Combine(_folder, "kasa"));
        var notePath = Path.Combine(vault, "🏰 300-Projects", "Pano", "Acik-Isler.md");
        Directory.CreateDirectory(Path.GetDirectoryName(notePath)!);
        File.WriteAllText(Path.Combine(vault, "beyin.py"), "# beyin");
        const string diskSentinel = "DOKUNULMAMALI";
        File.WriteAllText(notePath, diskSentinel);

        const string expectedRelative = "🏰 300-Projects/Pano/Acik-Isler.md";
        const string noteContent = "# Açık İşler\r\n- [ ] Test yaz\r\n";

        var calls = new List<(string Vault, string[] Args)>();
        string? capturedTempFile = null;
        string? capturedJson = null;
        bool hadBom = true;

        Task<(int Code, string Output)> FakeRun(string root, string[] args)
        {
            calls.Add((root, args));
            if (args[0] == "note-read")
            {
                var json = JsonSerializer.Serialize(new { exists = true, content = noteContent, sha256 = "sha-ilk" });
                return Task.FromResult((0, json));
            }

            if (args[0] == "note-edit")
            {
                capturedTempFile = args[2];
                byte[] raw = File.ReadAllBytes(capturedTempFile);
                hadBom = raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF;
                capturedJson = Encoding.UTF8.GetString(raw);
                return Task.FromResult((0, "{}"));
            }

            return Task.FromResult((1, ""));
        }

        var result = await StickyNotes.CompleteAsync(notePath, "Test yaz", FakeRun);

        Assert.Equal(StickyResult.Done, result);
        Assert.Equal(2, calls.Count);
        Assert.Equal(vault, calls[0].Vault);
        Assert.Equal(["note-read", expectedRelative], calls[0].Args);
        Assert.Equal(vault, calls[1].Vault);
        Assert.Equal(3, calls[1].Args.Length);
        Assert.Equal("note-edit", calls[1].Args[0]);
        Assert.Equal("--file", calls[1].Args[1]);

        Assert.NotNull(capturedTempFile);
        Assert.Equal(Path.Combine(vault, ".beyin-note-write"), Path.GetDirectoryName(capturedTempFile));
        Assert.StartsWith("ada-", Path.GetFileName(capturedTempFile));
        Assert.EndsWith(".json", capturedTempFile);
        Assert.False(hadBom);
        Assert.False(File.Exists(capturedTempFile));

        Assert.NotNull(capturedJson);
        using (var doc = JsonDocument.Parse(capturedJson))
        {
            var root = doc.RootElement;
            Assert.Equal(expectedRelative, root.GetProperty("source").GetString());
            Assert.Equal("sha-ilk", root.GetProperty("expected_sha256").GetString());
            var edits = root.GetProperty("edits");
            Assert.Equal(1, edits.GetArrayLength());
            Assert.Equal("- [ ] Test yaz\r\n", edits[0].GetProperty("old").GetString());
            Assert.Equal("- [x] Test yaz\r\n", edits[0].GetProperty("new").GetString());
        }

        Assert.Equal(diskSentinel, File.ReadAllText(notePath));
    }

    [Fact]
    public async Task CompleteAsyncInsideVaultRetriesOnceOnConflictThenDone()
    {
        var vault = Path.GetFullPath(Path.Combine(_folder, "kasa-retry"));
        var notePath = Path.Combine(vault, "not.md");
        Directory.CreateDirectory(vault);
        File.WriteAllText(Path.Combine(vault, "beyin.py"), "# beyin");
        File.WriteAllText(notePath, "DOKUNULMAMALI");

        int readCount = 0;
        int editCount = 0;
        var seenShas = new List<string>();
        var tempFiles = new List<string>();

        Task<(int Code, string Output)> FakeRun(string root, string[] args)
        {
            if (args[0] == "note-read")
            {
                readCount++;
                var content = readCount == 1
                    ? "- [ ] Görev\n"
                    : "- [x] Başka görev\n- [ ] Görev\n";
                var json = JsonSerializer.Serialize(new { exists = true, content, sha256 = $"sha-{readCount}" });
                return Task.FromResult((0, json));
            }

            editCount++;
            tempFiles.Add(args[2]);
            using var doc = JsonDocument.Parse(File.ReadAllText(args[2]));
            seenShas.Add(doc.RootElement.GetProperty("expected_sha256").GetString()!);
            return Task.FromResult((editCount == 1 ? 2 : 0, "{}"));
        }

        var result = await StickyNotes.CompleteAsync(notePath, "Görev", FakeRun);

        Assert.Equal(StickyResult.Done, result);
        Assert.Equal(2, readCount);
        Assert.Equal(2, editCount);
        Assert.Equal(["sha-1", "sha-2"], seenShas);
        Assert.All(tempFiles, f => Assert.False(File.Exists(f)));
        Assert.Equal("DOKUNULMAMALI", File.ReadAllText(notePath));
    }

    [Fact]
    public async Task CompleteAsyncInsideVaultReturnsConflictAfterTwoCode2()
    {
        var vault = Path.GetFullPath(Path.Combine(_folder, "kasa-conflict"));
        var notePath = Path.Combine(vault, "not.md");
        Directory.CreateDirectory(vault);
        File.WriteAllText(Path.Combine(vault, "beyin.py"), "# beyin");
        File.WriteAllText(notePath, "DOKUNULMAMALI");

        int readCount = 0;
        int editCount = 0;
        var tempFiles = new List<string>();

        Task<(int Code, string Output)> FakeRun(string root, string[] args)
        {
            if (args[0] == "note-read")
            {
                readCount++;
                var json = JsonSerializer.Serialize(new { exists = true, content = "- [ ] Görev\n", sha256 = $"sha-{readCount}" });
                return Task.FromResult((0, json));
            }

            editCount++;
            tempFiles.Add(args[2]);
            return Task.FromResult((2, "conflict"));
        }

        var result = await StickyNotes.CompleteAsync(notePath, "Görev", FakeRun);

        Assert.Equal(StickyResult.Conflict, result);
        Assert.Equal(2, readCount);
        Assert.Equal(2, editCount);
        Assert.All(tempFiles, f => Assert.False(File.Exists(f)));
        Assert.Equal("DOKUNULMAMALI", File.ReadAllText(notePath));
    }

    [Fact]
    public async Task CompleteAsyncInsideVaultHandlesMissingAndExceptionsCleanly()
    {
        var vault = Path.GetFullPath(Path.Combine(_folder, "kasa-hata"));
        var notePath = Path.Combine(vault, "not.md");
        Directory.CreateDirectory(vault);
        File.WriteAllText(Path.Combine(vault, "beyin.py"), "# beyin");

        // Madde yoksa note-edit çağrılmadan Missing döner.
        int editCalls = 0;
        var missing = await StickyNotes.CompleteAsync(notePath, "Yok", (_, args) =>
        {
            if (args[0] == "note-edit") editCalls++;
            return Task.FromResult((0, JsonSerializer.Serialize(new { exists = true, content = "- [x] Yok\n", sha256 = "s" })));
        });
        Assert.Equal(StickyResult.Missing, missing);
        Assert.Equal(0, editCalls);

        // exists: false -> Failed.
        var notFound = await StickyNotes.CompleteAsync(notePath, "A", (_, _) =>
            Task.FromResult((0, """{"exists":false}""")));
        Assert.Equal(StickyResult.Failed, notFound);

        // note-edit sırasında istisna -> Failed ve geçici dosya silinmiş olur.
        string? failedTemp = null;
        var failed = await StickyNotes.CompleteAsync(notePath, "A", (_, args) =>
        {
            if (args[0] == "note-read")
                return Task.FromResult((0, JsonSerializer.Serialize(new { exists = true, content = "- [ ] A\n", sha256 = "s" })));
            failedTemp = args[2];
            throw new Win32Exception("py yok");
        });
        Assert.Equal(StickyResult.Failed, failed);
        Assert.NotNull(failedTemp);
        Assert.False(File.Exists(failedTemp));
    }
}
