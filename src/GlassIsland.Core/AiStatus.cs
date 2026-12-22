using System.Text.Json;

namespace GlassIsland.Core;

/// <summary>Waiting: araç kullanıcıdan onay/girdi bekliyor (ör. Claude izin istiyor).</summary>
public enum AiState { Running, Done, Error, Waiting }

public record AiStatus(string Source, AiState State, string Text, long? Tokens, DateTime UpdatedAt)
{
    /// <summary>Yerel durum adresine gönderilen JSON gövdesini okur.</summary>
    public static bool TryParse(string json, DateTime now, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out AiStatus? status)
    {
        status = null;
        if (string.IsNullOrWhiteSpace(json)) return false;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return false;
            if (!root.TryGetProperty("state", out var st) || st.ValueKind != JsonValueKind.String) return false;
            AiState state;
            switch (st.GetString()!.Trim().ToLowerInvariant())
            {
                case "running": state = AiState.Running; break;
                case "done": state = AiState.Done; break;
                case "error": state = AiState.Error; break;
                case "waiting": state = AiState.Waiting; break;
                default: return false;
            }
            var source = Str(root, "source");
            var text = Str(root, "text") ?? "";
            long? tokens = root.TryGetProperty("tokens", out var t) && t.ValueKind == JsonValueKind.Number && t.TryGetInt64(out var n) && n >= 0 ? n : null;
            status = new AiStatus(string.IsNullOrWhiteSpace(source) ? Lang.T("Uygulama") : source!, state, text, tokens, now);
            return true;
        }
        catch (JsonException) { return false; }
    }

    static string? Str(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
