using System.Globalization;
using System.Text.Json;

namespace GlassIsland.Core;

/// <summary>
/// `agy usage --output-format json` çıktısı: Antigravity (Gemini) hesabının 5 saatlik ve haftalık kalan kotası.
/// "Gemini Models" grubu (gemini-5h / gemini-weekly) okunur; remaining_fraction kalan orandır.
/// </summary>
public static class AgyUsage
{
    // Antigravity IDE kullanımı yerelde görünmediği için en geç saatte bir yenile.
    public static bool ShouldRead(DateTime? lastRead, DateTime? lastUse, DateTime now) =>
        lastRead is not { } read || lastUse > read || now - read >= TimeSpan.FromHours(1);

    public static SourceLimits? Parse(string json, DateTime nowUtc)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("command", out var cmd) || !cmd.TryGetProperty("data", out var data) ||
                !data.TryGetProperty("groups", out var groups) || groups.ValueKind != JsonValueKind.Array) return null;
            LimitWindow? five = null, week = null;
            foreach (var g in groups.EnumerateArray())
            {
                if (!g.TryGetProperty("buckets", out var buckets) || buckets.ValueKind != JsonValueKind.Array) continue;
                foreach (var b in buckets.EnumerateArray())
                {
                    var id = b.TryGetProperty("id", out var v) ? v.GetString() : null;
                    if (id is not ("gemini-5h" or "gemini-weekly")) continue;
                    var w = Window(b, nowUtc, id == "gemini-5h" ? TimeSpan.FromHours(5) : TimeSpan.FromDays(7));
                    if (id == "gemini-5h") five = w; else week = w;
                }
            }
            return five == null && week == null ? null : new SourceLimits("Gemini", five, week, nowUtc);
        }
        catch (JsonException) { return null; }
    }

    static LimitWindow? Window(JsonElement b, DateTime nowUtc, TimeSpan length)
    {
        if (!b.TryGetProperty("remaining_fraction", out var f) || f.ValueKind != JsonValueKind.Number) return null;
        // Sıfırlanma zamanı yoksa (pencere hiç kullanılmamış) en geç bir pencere boyu sonra yenilenir.
        DateTime reset = nowUtc + length;
        if (b.TryGetProperty("reset_time", out var r) && r.ValueKind == JsonValueKind.String &&
            DateTimeOffset.TryParse(r.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var t))
            reset = t.UtcDateTime;
        return new LimitWindow(Math.Clamp((1 - f.GetDouble()) * 100, 0, 100), reset);
    }
}
