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
        long input = 0, output = 0, create = 0, read = 0;
        var seen = new HashSet<string>();
        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            try
            {
                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object) continue;
                if (!root.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String || type.GetString() != "assistant") continue;
                if (!root.TryGetProperty("message", out var msg) || msg.ValueKind != JsonValueKind.Object) continue;
                if (!msg.TryGetProperty("usage", out var usage) || usage.ValueKind != JsonValueKind.Object) continue;
                // Claude Code aynı mesajı içerik parçası başına ayrı satıra yazar: kimliğe göre tekilleştir.
                if (msg.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String && !seen.Add(id.GetString()!)) continue;
                input += Read(usage, "input_tokens");
                output += Read(usage, "output_tokens");
                create += Read(usage, "cache_creation_input_tokens");
                read += Read(usage, "cache_read_input_tokens");
            }
            catch (JsonException) { /* yarım yazılmış ya da bozuk satır */ }
        }
        return new TokenUsage(input, output, create, read);
    }

    static long Read(JsonElement usage, string name) =>
        usage.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : 0;
}
