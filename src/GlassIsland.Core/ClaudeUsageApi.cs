using System.Globalization;
using System.Text.Json;

namespace GlassIsland.Core;

/// <summary>
/// Claude Code'un /usage ekranının kullandığı (belgelenmemiş) api/oauth/usage yanıtı.
/// Masaüstü uygulaması statusLine çalıştırmadığı için Claude limitleri buradan alınır.
/// </summary>
public static class ClaudeUsageApi
{
    public const string Url = "https://api.anthropic.com/api/oauth/usage";
    public const string Beta = "oauth-2025-04-20";

    /// <summary>~/.claude/.credentials.json içinden erişim anahtarı; süresi dolmuşsa null (Claude kendisi yeniler).</summary>
    public static string? ReadAccessToken(string credentialsJson, DateTime nowUtc)
    {
        try
        {
            using var doc = JsonDocument.Parse(credentialsJson);
            if (!doc.RootElement.TryGetProperty("claudeAiOauth", out var o)) return null;
            if (!o.TryGetProperty("accessToken", out var t) || t.ValueKind != JsonValueKind.String) return null;
            if (o.TryGetProperty("expiresAt", out var e) && e.TryGetInt64(out var ms) &&
                DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime <= nowUtc.AddMinutes(1))
                return null;
            return t.GetString();
        }
        catch (JsonException) { return null; }
    }

    /// <summary>Anahtarın süresi dolmuş ama Claude Code'un yenileyebileceği bir giriş var mı?</summary>
    public static bool NeedsRenewal(string credentialsJson, DateTime nowUtc)
    {
        if (ReadAccessToken(credentialsJson, nowUtc) != null) return false;
        try
        {
            using var doc = JsonDocument.Parse(credentialsJson);
            return doc.RootElement.TryGetProperty("claudeAiOauth", out var o) &&
                   o.TryGetProperty("refreshToken", out var r) && r.ValueKind == JsonValueKind.String;
        }
        catch (JsonException) { return false; }
    }

    public static SourceLimits? Parse(string json, DateTime nowUtc)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var five = Window(doc.RootElement, "five_hour");
            var week = Window(doc.RootElement, "seven_day");
            if (five == null && week == null) return null;
            return new SourceLimits("Claude", five, week, nowUtc);
        }
        catch (JsonException) { return null; }
    }

    static LimitWindow? Window(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var w) || w.ValueKind != JsonValueKind.Object) return null;
        double? used = Num(w, "utilization_precise") ?? Num(w, "utilization");
        if (used == null) return null;
        if (!w.TryGetProperty("resets_at", out var r) || r.ValueKind != JsonValueKind.String ||
            !DateTimeOffset.TryParse(r.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var reset))
            return null;
        return new LimitWindow(used.Value, reset.UtcDateTime);
    }

    static double? Num(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
}
