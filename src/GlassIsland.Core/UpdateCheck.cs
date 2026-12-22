using System.Text.Json;

namespace GlassIsland.Core;

public sealed record AppUpdate(string Version, string Url);

/// <summary>GitHub'ın "son yayın" yanıtını okur. Beklenmeyen her yanıt "yeni sürüm yok" sayılır.</summary>
public static class UpdateCheck
{
    public const string Latest = "https://api.github.com/repos/MoonBorn0/GlassIsland/releases/latest";
    /// <summary>Yalnızca bu depoya giden bağlantı açılır.</summary>
    const string Repository = "https://github.com/MoonBorn0/GlassIsland/";

    public static AppUpdate? Newer(string json, Version current)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            string? Read(string key) => root.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            bool Flag(string key) => root.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.True;
            if (Flag("draft") || Flag("prerelease")) return null;
            var tag = Read("tag_name")?.TrimStart('v', 'V');
            if (!System.Version.TryParse(tag, out var version) || Normalize(version) <= Normalize(current)) return null;
            return Read("html_url") is { } url && url.StartsWith(Repository, StringComparison.OrdinalIgnoreCase) ? new(tag, url) : null;
        }
        catch (JsonException) { return null; }
    }

    // "1.0" ile "1.0.0" aynı sürümdür; Version eksik haneyi -1 sayar.
    static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0));
}
