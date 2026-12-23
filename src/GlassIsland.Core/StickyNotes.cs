using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace GlassIsland.Core;

public sealed record StickyStep(string Topic, string Text);

/// <summary>Title: ilk "# " başlığı, yoksa verilen ad. Items: "- [ ]" maddeleri. Steps: "## Active Threads" altındaki "### " konularının son "sonraki adım" içeren maddesi (yoksa son maddesi); boş metinli konu atlanır.</summary>
public sealed record StickyNote(string Title, IReadOnlyList<string> Items, IReadOnlyList<StickyStep> Steps);

public enum StickyResult { Done, Missing, Conflict, Failed }

/// <summary>Yapışkan markdown notlarını ayrıştırır ve işaretsiz maddeleri güvenli biçimde tamamlar.</summary>
public static class StickyNotes
{
    static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);
    static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static StickyNote Parse(string text, string fallbackTitle)
    {
        if (string.IsNullOrEmpty(text))
            return new(fallbackTitle, Array.Empty<string>(), Array.Empty<StickyStep>());

        if (text[0] == '\ufeff')
            text = text[1..];

        string? title = null;
        var items = new List<string>();
        var steps = new List<StickyStep>();

        int threadsState = 0; // 0: başlamadı, 1: Active Threads içinde, 2: bitti
        string? topic = null;
        var bullets = new List<string>();

        void FlushTopic()
        {
            if (!string.IsNullOrWhiteSpace(topic))
            {
                string? chosen = null;
                for (int i = bullets.Count - 1; i >= 0; i--)
                {
                    if (bullets[i].Contains("sonraki adım", StringComparison.OrdinalIgnoreCase))
                    {
                        chosen = bullets[i];
                        break;
                    }
                }

                chosen ??= bullets.Count > 0 ? bullets[^1] : null;
                if (!string.IsNullOrWhiteSpace(chosen))
                    steps.Add(new(topic, chosen));
            }

            topic = null;
            bullets.Clear();
        }

        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } line)
        {
            var trimmed = line.Trim();

            if (title is null && trimmed.StartsWith("# ", StringComparison.Ordinal))
            {
                var candidate = trimmed[2..].Trim();
                if (candidate.Length > 0)
                    title = candidate;
            }

            if (trimmed.StartsWith("- [ ]", StringComparison.Ordinal))
            {
                var itemText = trimmed[5..].Trim();
                if (itemText.Length > 0)
                    items.Add(itemText);
            }

            if (threadsState == 0)
            {
                if (trimmed == "## Active Threads")
                    threadsState = 1;
                continue;
            }

            if (threadsState != 1)
                continue;

            if (trimmed.StartsWith("## ", StringComparison.Ordinal))
            {
                FlushTopic();
                threadsState = 2;
                continue;
            }

            if (trimmed.StartsWith("### ", StringComparison.Ordinal))
            {
                FlushTopic();
                var nextTopic = trimmed[4..].Trim();
                topic = nextTopic.Length > 0 ? nextTopic : null;
                continue;
            }

            if (topic is not null)
            {
                var left = line.TrimStart();
                if (left.StartsWith("- ", StringComparison.Ordinal) || left.StartsWith("* ", StringComparison.Ordinal))
                {
                    var bullet = left[2..].Trim();
                    if (bullet.Length > 0)
                        bullets.Add(bullet);
                }
            }
        }

        if (threadsState == 1)
            FlushTopic();

        return new(title ?? fallbackTitle, items, steps);
    }

    /// <summary>Maddenin ilk işaretsiz satırını "- [x]" yapan, dosyada TEK olan (Old, New) metin çifti; madde yoksa null. BOM, girinti, CRLF/LF aynen kalır. Satır birden çok geçiyorsa komşu satırlarla genişletilir. Old, New ile değiştirilince yalnızca bir "[ ]" değişir.</summary>
    public static (string Old, string New)? Complete(string text, string item)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrWhiteSpace(item))
            return null;

        var target = item.Trim();
        var lines = SplitLinesKeepEnds(text);

        for (int idx = 0; idx < lines.Count; idx++)
        {
            var rawLine = lines[idx];
            var clean = rawLine.StartsWith('\ufeff') ? rawLine[1..] : rawLine;
            var trimmed = clean.Trim();
            if (!trimmed.StartsWith("- [ ]", StringComparison.Ordinal))
                continue;
            if (!string.Equals(trimmed[5..].Trim(), target, StringComparison.Ordinal))
                continue;

            int mark = rawLine.IndexOf("- [ ]", StringComparison.Ordinal);
            var newLine = string.Concat(rawLine.AsSpan(0, mark), "- [x]".AsSpan(), rawLine.AsSpan(mark + 5));

            int start = idx;
            int end = idx + 1;
            string oldBlock = rawLine;
            string newBlock = newLine;

            while (HasMultipleOccurrences(text, oldBlock))
            {
                if (start > 0)
                {
                    start--;
                    oldBlock = lines[start] + oldBlock;
                    newBlock = lines[start] + newBlock;
                }
                else if (end < lines.Count)
                {
                    oldBlock += lines[end];
                    newBlock += lines[end];
                    end++;
                }
                else
                {
                    break;
                }
            }

            return (oldBlock, newBlock);
        }

        return null;
    }

    /// <summary>Dosyayı içeren klasörlerden birinde beyin.py varsa o kasanın kökü, yoksa null.</summary>
    public static string? FindVault(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        try
        {
            var full = Path.GetFullPath(path);
            var dir = Directory.Exists(full) ? full : Path.GetDirectoryName(full);
            while (!string.IsNullOrEmpty(dir))
            {
                if (File.Exists(Path.Combine(dir, "beyin.py")))
                    return dir;
                dir = Path.GetDirectoryName(dir);
            }
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException)
        {
        }

        return null;
    }

    /// <summary>run: (kasa kökü, argümanlar) -> (çıkış kodu, stdout). null ise "py -3 beyin.py ..." çalıştırılır.</summary>
    public static async Task<StickyResult> CompleteAsync(
        string path,
        string item,
        Func<string, string[], Task<(int Code, string Output)>>? run = null)
    {
        if (string.IsNullOrWhiteSpace(path))
            return StickyResult.Failed;

        try
        {
            var fullPath = Path.GetFullPath(path);
            var vault = FindVault(fullPath);
            return vault is not null
                ? await CompleteInVaultAsync(vault, fullPath, item, run ?? RunBeyinAsync).ConfigureAwait(false)
                : await CompleteFileAsync(fullPath, item).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException
            or UnauthorizedAccessException
            or JsonException
            or Win32Exception
            or InvalidOperationException
            or OperationCanceledException
            or TimeoutException
            or ArgumentException
            or NotSupportedException)
        {
            return StickyResult.Failed;
        }
    }

    static async Task<StickyResult> CompleteInVaultAsync(
        string vault,
        string fullPath,
        string item,
        Func<string, string[], Task<(int Code, string Output)>> runner)
    {
        var relativePath = Path.GetRelativePath(vault, fullPath).Replace('\\', '/');
        if (relativePath is "." or ".." || relativePath.StartsWith("../", StringComparison.Ordinal))
            return StickyResult.Failed;

        for (int attempt = 0; attempt < 2; attempt++)
        {
            var (readCode, readOutput) = await runner(vault, ["note-read", relativePath]).ConfigureAwait(false);
            if (readCode != 0)
                return StickyResult.Failed;

            string content;
            string sha256;
            using (var doc = JsonDocument.Parse(readOutput))
            {
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                    return StickyResult.Failed;

                if (root.TryGetProperty("exists", out var existsProp) && existsProp.ValueKind != JsonValueKind.True)
                    return StickyResult.Failed;

                if (!root.TryGetProperty("content", out var contentProp) || contentProp.ValueKind != JsonValueKind.String
                    || !root.TryGetProperty("sha256", out var shaProp) || shaProp.ValueKind != JsonValueKind.String)
                    return StickyResult.Failed;

                content = contentProp.GetString()!;
                sha256 = shaProp.GetString()!;
                if (string.IsNullOrEmpty(sha256))
                    return StickyResult.Failed;
            }

            var edit = Complete(content, item);
            if (edit is null)
                return StickyResult.Missing;

            var writeDir = Path.Combine(vault, ".beyin-note-write");
            Directory.CreateDirectory(writeDir);
            var tempFile = Path.Combine(writeDir, $"ada-{Guid.NewGuid():N}.json");

            var payload = JsonSerializer.Serialize(new
            {
                source = relativePath,
                expected_sha256 = sha256,
                edits = new[] { new { old = edit.Value.Old, @new = edit.Value.New } },
            });

            int editCode;
            try
            {
                await File.WriteAllTextAsync(tempFile, payload, Utf8NoBom).ConfigureAwait(false);
                (editCode, _) = await runner(vault, ["note-edit", "--file", tempFile]).ConfigureAwait(false);
            }
            finally
            {
                TryDelete(tempFile);
            }

            if (editCode == 0)
                return StickyResult.Done;

            if (editCode == 2)
            {
                if (attempt == 0)
                    continue;
                return StickyResult.Conflict;
            }

            return StickyResult.Failed;
        }

        return StickyResult.Conflict;
    }

    static async Task<StickyResult> CompleteFileAsync(string fullPath, string item)
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (!File.Exists(fullPath))
                return StickyResult.Failed;

            byte[] originalBytes = await File.ReadAllBytesAsync(fullPath).ConfigureAwait(false);
            // Sıkı UTF-8 çözümü; varsa baştaki BOM '\ufeff' karakteri olarak kalır.
            string text = StrictUtf8.GetString(originalBytes);

            var edit = Complete(text, item);
            if (edit is null)
                return StickyResult.Missing;

            int index = text.IndexOf(edit.Value.Old, StringComparison.Ordinal);
            if (index < 0)
                return StickyResult.Failed;

            string updated = string.Concat(
                text.AsSpan(0, index),
                edit.Value.New.AsSpan(),
                text.AsSpan(index + edit.Value.Old.Length));
            byte[] updatedBytes = StrictUtf8.GetBytes(updated);

            string tempPath = $"{fullPath}.{Guid.NewGuid():N}.tmp";
            bool moved = false;
            try
            {
                await File.WriteAllBytesAsync(tempPath, updatedBytes).ConfigureAwait(false);

                // Taşımadan hemen önce eşzamanlı değişim kontrolü.
                byte[] currentBytes = await File.ReadAllBytesAsync(fullPath).ConfigureAwait(false);
                if (!originalBytes.AsSpan().SequenceEqual(currentBytes))
                {
                    TryDelete(tempPath);
                    if (attempt == 0)
                        continue;
                    return StickyResult.Conflict;
                }

                File.Move(tempPath, fullPath, overwrite: true);
                moved = true;
                return StickyResult.Done;
            }
            finally
            {
                if (!moved)
                    TryDelete(tempPath);
            }
        }

        return StickyResult.Conflict;
    }

    static async Task<(int Code, string Output)> RunBeyinAsync(string vault, string[] args)
    {
        var psi = new ProcessStartInfo("py")
        {
            WorkingDirectory = vault,
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        psi.ArgumentList.Add("-3");
        psi.ArgumentList.Add("beyin.py");
        foreach (var arg in args)
            psi.ArgumentList.Add(arg);
        psi.Environment["PYTHONUTF8"] = "1";
        psi.Environment["PYTHONIOENCODING"] = "utf-8";

        using var process = Process.Start(psi) ?? throw new InvalidOperationException("py başlatılamadı.");
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));

        // Boru dolup kilitlenmesin diye stdout ve stderr eşzamanlı okunur.
        var stdoutTask = process.StandardOutput.ReadToEndAsync(cts.Token);
        var stderrTask = process.StandardError.ReadToEndAsync(cts.Token);

        try
        {
            await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            string stdout = await stdoutTask.ConfigureAwait(false);
            _ = await stderrTask.ConfigureAwait(false);
            return (process.ExitCode, stdout);
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
            {
            }

            await Task.WhenAll(
                stdoutTask.ContinueWith(_ => { }, TaskScheduler.Default),
                stderrTask.ContinueWith(_ => { }, TaskScheduler.Default)).ConfigureAwait(false);
            throw;
        }
    }

    static List<string> SplitLinesKeepEnds(string text)
    {
        var lines = new List<string>();
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n')
                    i++;
                lines.Add(text[start..(i + 1)]);
                start = i + 1;
            }
            else if (c == '\n')
            {
                lines.Add(text[start..(i + 1)]);
                start = i + 1;
            }
        }

        if (start < text.Length)
            lines.Add(text[start..]);

        return lines;
    }

    static bool HasMultipleOccurrences(string text, string value)
    {
        int first = text.IndexOf(value, StringComparison.Ordinal);
        return first >= 0 && text.IndexOf(value, first + 1, StringComparison.Ordinal) >= 0;
    }

    static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
