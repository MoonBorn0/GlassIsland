using System.Text.Json;
using System.Text.Json.Nodes;

namespace GlassIsland.Core;

public static class ClaudeHookInstaller
{
    const string Url = "http://localhost:47821/claude-hook";
    const string StatusUrl = "http://localhost:47821/claude-statusline";
    const string Command = "curl -s -m 2 -X POST -H \"Content-Type: application/json\" --data-binary @- " + Url + " || exit 0";
    static readonly string[] Events = ["Notification", "PreToolUse", "PostToolUse", "UserPromptSubmit", "Stop", "SubagentStop", "SessionEnd"];
    // Kullanıcının dosyasındaki Türkçe karakterler ve && gibi işaretler \uXXXX olarak bozulmasın.
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    static JsonObject Parse(string? json) => string.IsNullOrWhiteSpace(json) ? new JsonObject()
        : JsonNode.Parse(json) as JsonObject ?? throw new JsonException("Claude ayarları bir JSON nesnesi olmalı.");

    static bool UsesUrl(JsonNode? node, string url) => node is JsonObject obj && obj["command"] is JsonValue v
        && v.TryGetValue<string>(out var command) && command.Contains(url, StringComparison.Ordinal);

    static bool Ours(JsonNode? node) => UsesUrl(node, Url);

    static bool ContainsHook(JsonArray groups) =>
        groups.OfType<JsonObject>().Any(g => g["hooks"] is JsonArray commands && commands.Any(Ours));

    public static bool IsInstalled(string? json)
    {
        var root = Parse(json);
        return root["statusLine"] != null && root["hooks"] is JsonObject hooks
            && Events.All(name => hooks[name] is JsonArray groups && ContainsHook(groups));
    }

    public static string Install(string? json) => Install(json, out _);

    public static string Install(string? json, out bool keptForeignStatusLine)
    {
        var root = Parse(json);
        keptForeignStatusLine = root["statusLine"] != null && !UsesUrl(root["statusLine"], StatusUrl);
        root["statusLine"] ??= new JsonObject
        {
            ["type"] = "command",
            ["command"] = "curl -s -m 2 -X POST --data-binary @- " + StatusUrl + " || exit 0",
            ["padding"] = 0
        };
        if (!root.ContainsKey("hooks")) root.Add("hooks", new JsonObject());
        var hooks = root["hooks"] as JsonObject ?? throw new JsonException("hooks bir nesne olmalı.");
        foreach (var name in Events)
        {
            if (!hooks.ContainsKey(name)) hooks.Add(name, new JsonArray());
            var groups = hooks[name] as JsonArray ?? throw new JsonException($"{name} bir dizi olmalı.");
            if (ContainsHook(groups)) continue;
            groups.Add(new JsonObject
            {
                ["matcher"] = "",
                ["hooks"] = new JsonArray(new JsonObject { ["type"] = "command", ["command"] = Command, ["timeout"] = 3 })
            });
        }
        return root.ToJsonString(Options);
    }

    public static string Uninstall(string? json)
    {
        var root = Parse(json);
        if (UsesUrl(root["statusLine"], StatusUrl)) root.Remove("statusLine");
        if (root["hooks"] is JsonObject hooks && hooks.Count > 0)
        {
            foreach (var name in Events)
            {
                if (hooks[name] is not JsonArray groups || groups.Count == 0) continue;
                foreach (var group in groups.OfType<JsonObject>().ToArray())
                {
                    if (group["hooks"] is not JsonArray commands || !commands.Any(Ours)) continue;
                    foreach (var command in commands.Where(Ours).ToArray()) commands.Remove(command);
                    if (commands.Count == 0 && group.All(p => p.Key == "hooks" || (p.Key == "matcher" && p.Value?.ToString() == "")))
                        groups.Remove(group);
                }
                if (groups.Count == 0) hooks.Remove(name);
            }
            if (hooks.Count == 0) root.Remove("hooks");
        }
        return root.ToJsonString(Options);
    }
}
