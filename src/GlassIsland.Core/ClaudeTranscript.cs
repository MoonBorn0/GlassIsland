using System.Text.Json;

namespace GlassIsland.Core;

public record TokenUsage(long Input, long Output, long CacheCreation, long CacheRead)
{
    public static readonly TokenUsage Zero = new(0, 0, 0, 0);
    public long Total => Input + Output + CacheCreation + CacheRead;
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
public sealed class TranscriptAccumulator
{
    long _input, _output, _create, _read;
    readonly HashSet<string> _seen = new();

    public TokenUsage Usage => new(_input, _output, _create, _read);

    public void Add(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return;
            if (!root.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String || type.GetString() != "assistant") return;
            if (!root.TryGetProperty("message", out var msg) || msg.ValueKind != JsonValueKind.Object) return;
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
}
