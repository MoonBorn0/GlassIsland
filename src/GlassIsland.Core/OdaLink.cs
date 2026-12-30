using System;
using System.Text.Json;

namespace GlassIsland.Core;

public sealed record OdaState(bool Voice, int Unread);

public static class OdaLink
{
    public static readonly Uri Site = new("https://oda.sengineer.workers.dev");

    public static bool SameOrigin(string? url, Uri site)
    {
        if (string.IsNullOrWhiteSpace(url) || site is null || !site.IsAbsoluteUri) return false;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var parsed)) return false;
        return parsed.Scheme.Equals(site.Scheme, StringComparison.OrdinalIgnoreCase)
            && parsed.IdnHost.Equals(site.IdnHost, StringComparison.OrdinalIgnoreCase)
            && parsed.Port == site.Port
            && string.IsNullOrEmpty(parsed.UserInfo);
    }

    public static bool OpensOutside(string? url, Uri site)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var parsed)) return false;
        return (parsed.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                || parsed.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            && !SameOrigin(url, site);
    }

    public static OdaState? Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("t", out var type) || type.ValueKind != JsonValueKind.String
                || type.GetString() != "oda"
                || !root.TryGetProperty("voice", out var voice) || voice.ValueKind is not (JsonValueKind.True or JsonValueKind.False)
                || !root.TryGetProperty("unread", out var unread) || unread.ValueKind != JsonValueKind.Number
                || !unread.TryGetInt32(out int count)) return null;
            return new OdaState(voice.GetBoolean(), Math.Clamp(count, 0, 999));
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
