using System.Text;
using System.Text.Json;

namespace GlassIsland.Core;

public record TokenUsage(long Input, long Output, long CacheCreation, long CacheRead)
{
    public static readonly TokenUsage Zero = new(0, 0, 0, 0);
    public long Total => Input + Output + CacheCreation + CacheRead;
    /// <summary>Önbellekten tekrar okunanlar hariç: o oturumda yeni işlenen token.</summary>
    public long Fresh => Input + Output + CacheCreation;
}

/// <summary>Claude Code konuşma kaydı (JSONL) satırlarından token kullanımını toplar.</summary>
public static class ClaudeTranscript
{
    public static TokenUsage SumUsage(IEnumerable<string> lines)
    {
        var acc = new TranscriptAccumulator();
        foreach (var line in lines) acc.Add(line);
        return acc.Usage;
    }
}

/// <summary>Satırları parça parça ekleyerek toplam kullanımı tutar (büyük dosyaları baştan okumamak için).</summary>
public sealed class TranscriptAccumulator : ITranscript
{
    long _input, _output, _create, _read;
    readonly HashSet<string> _seen = new();

    public TokenUsage Usage => new(_input, _output, _create, _read);

    /// <summary>Son anlamlı kayıt Claude'un devam edeceğini gösteriyor mu (araç çağrısı ya da kullanıcı mesajı)?</summary>
    public bool Pending { get; private set; }

    /// <summary>Oturumun açıldığı klasörün adı (sonradan değişen çalışma klasörü değil).</summary>
    public string? Folder { get; private set; }

    /// <summary>Claude'un işi bitirirken yazdığı son metin; yeni istem gelince silinir.</summary>
    public string? LastMessage { get; private set; }

    /// <summary>Kullanıcı son işi yarıda kesti (ör. soruyu ya da izni Esc ile kapattı).</summary>
    public bool Interrupted { get; private set; }

    public void Add(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return;
            if (!root.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String) return;
            var kind = type.GetString();
            root.TryGetProperty("message", out var msg);
            Folder ??= FolderName.Of(root.Field("cwd"));
            if (kind == "user") { Interrupted = IsInterrupt(msg); Pending = !Interrupted; LastMessage = null; return; }
            if (kind != "assistant" || msg.ValueKind != JsonValueKind.Object) return;
            Pending = HasBlock(msg, "tool_use");
            LastMessage = msg.Field("stop_reason") is { ValueKind: JsonValueKind.String } stop && stop.ValueEquals("end_turn") ? TextOf(msg) ?? LastMessage : null;
            if (!msg.TryGetProperty("usage", out var usage) || usage.ValueKind != JsonValueKind.Object) return;
            // Claude Code aynı mesajı içerik parçası başına ayrı satıra yazar: kimliğe göre tekilleştir.
            if (msg.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String && !_seen.Add(id.GetString()!)) return;
            _input += Read(usage, "input_tokens");
            _output += Read(usage, "output_tokens");
            _create += Read(usage, "cache_creation_input_tokens");
            _read += Read(usage, "cache_read_input_tokens");
        }
        catch (JsonException) { /* yarım yazılmış ya da bozuk satır */ }
    }

    static long Read(JsonElement usage, string name) =>
        usage.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : 0;

    static bool HasBlock(JsonElement msg, string blockType)
    {
        if (!msg.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array) return false;
        foreach (var b in content.EnumerateArray())
            if (b.ValueKind == JsonValueKind.Object && b.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String && t.GetString() == blockType)
                return true;
        return false;
    }

    static string? TextOf(JsonElement msg)
    {
        if (msg.Field("content") is not { ValueKind: JsonValueKind.Array } content) return null;
        var parts = content.EnumerateArray().Select(b => b.Field("text")).Where(t => t.ValueKind == JsonValueKind.String).Select(t => t.GetString());
        var text = string.Join("\n\n", parts);
        return text.Length > 0 ? text : null;
    }

    static bool IsInterrupt(JsonElement msg)
    {
        if (msg.ValueKind != JsonValueKind.Object || !msg.TryGetProperty("content", out var content)) return false;
        if (content.ValueKind == JsonValueKind.String) return content.GetString()!.StartsWith("[Request interrupted", StringComparison.Ordinal);
        if (content.ValueKind != JsonValueKind.Array) return false;
        foreach (var b in content.EnumerateArray())
            if (b.ValueKind == JsonValueKind.Object && b.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String
                && t.GetString()!.StartsWith("[Request interrupted", StringComparison.Ordinal))
                return true;
        return false;
    }
}

/// <summary>Bir kayıt dosyasını parça parça okur: yalnızca tamamlanmış satırları işler, kısalırsa baştan başlar.</summary>
public sealed class TranscriptFile : TranscriptFile<TranscriptAccumulator>
{
    public TokenUsage Usage => Data.Usage;
    public bool Pending => Data.Pending;
}

public interface ITranscript
{
    void Add(string line);
    void AddUtf8(ReadOnlyMemory<byte> line) => Add(Encoding.UTF8.GetString(line.Span).TrimEnd('\r'));
}

public class TranscriptFile<T> where T : ITranscript, new()
{
    public T Data { get; private set; } = new();
    long _offset;
    public long Length { get; private set; }

    public void Poll(Stream stream, byte[]? readBuffer = null)
    {
        var length = stream.Length;
        if (length < Length || length < _offset) { Data = new T(); _offset = 0; }
        if (length == _offset) { Length = length; return; }
        stream.Position = _offset;
        var buffer = readBuffer ?? new byte[1 << 20];
        using var pending = new MemoryStream();
        int n;
        while ((n = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            int start = 0;
            while (start < n)
            {
                int i = Array.IndexOf(buffer, (byte)'\n', start, n - start);
                if (i < 0) break;
                long size = pending.Length + i - start;
                if (pending.Length == 0) Data.AddUtf8(buffer.AsMemory(start, i - start));
                else
                {
                    pending.Write(buffer, start, i - start);
                    Data.AddUtf8(pending.GetBuffer().AsMemory(0, (int)pending.Length));
                }
                _offset += size + 1;
                pending.SetLength(0);
                start = i + 1;
            }
            pending.Write(buffer, start, n - start); // yarım satır: bir sonraki okumada tamamlanır
        }
        Length = length;
    }
}

/// <summary>Ana oturum dosyası ile onun alt ajan (subagents) dosyalarını aynı oturum altında toplar.</summary>
public static class ClaudeSessionKey
{
    public static string For(string path)
    {
        var dir = Path.GetDirectoryName(path) ?? "";
        if (string.Equals(Path.GetFileName(dir), "subagents", StringComparison.OrdinalIgnoreCase))
            return Path.GetDirectoryName(dir) ?? dir;
        return Path.Combine(dir, Path.GetFileNameWithoutExtension(path));
    }
}
