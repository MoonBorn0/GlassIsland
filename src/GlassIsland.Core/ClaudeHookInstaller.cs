using System.Text.Json;
using System.Text.Json.Nodes;

namespace GlassIsland.Core;

/// <summary>Claude Code'un settings.json dosyasındaki ve Codex'in hooks.json dosyasındaki GlassIsland kancaları.</summary>
public static class ClaudeHookInstaller
{
    public const string KeyHeader = "X-GlassIsland-Key";
    const string PermissionEvent = "PermissionRequest";
    const string ClaudePermissionUrl = "http://localhost:47821/claude-permission";
    const string CodexPermissionUrl = "http://localhost:47821/codex-permission";
    /// <summary>Ada süresi dolunca kendisi yanıt verir; kancanın süresi ondan biraz uzun olmalı.</summary>
    static readonly int PermissionTimeout = (int)PermissionQueue.AnswerWindow.TotalSeconds + 10;
    const string Url = "http://localhost:47821/claude-hook";
    const string StatusUrl = "http://localhost:47821/claude-statusline";
    const string Command = "curl -s -m 2 -X POST -H \"Content-Type: application/json\" --data-binary @- " + Url + " || exit 0";
    static readonly string[] Events = ["Notification", "PreToolUse", "PostToolUse", "UserPromptSubmit", "Stop", "SubagentStop", "SessionEnd"];
    // Kullanıcının dosyasındaki Türkçe karakterler ve && gibi işaretler \uXXXX olarak bozulmasın.
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    static JsonObject Parse(string? json) => string.IsNullOrWhiteSpace(json) ? new JsonObject()
        : JsonNode.Parse(json) as JsonObject ?? throw new JsonException(Lang.T("Claude ayarları bir JSON nesnesi olmalı."));

    static bool UsesUrl(JsonNode? node, string url) => node is JsonObject obj && obj["command"] is JsonValue v
        && v.TryGetValue<string>(out var command) && command.Contains(url, StringComparison.Ordinal);

    static bool Ours(JsonNode? node) => UsesUrl(node, Url);

    static bool ContainsHook(JsonArray groups) =>
        groups.OfType<JsonObject>().Any(g => g["hooks"] is JsonArray commands && commands.Any(Ours));

    // Komut yerine http kancası: Git Bash olmayan Windows'ta başarısız bir komut kancası izni reddedebiliyor.
    // GlassIsland kapalıyken http isteği yalnızca başarısız olur ve Claude normal sorusunu gösterir.
    static JsonObject ClaudePermission(string key) => new()
    {
        ["type"] = "http",
        ["url"] = ClaudePermissionUrl,
        ["headers"] = new JsonObject { [KeyHeader] = key },
        ["timeout"] = PermissionTimeout
    };

    // Codex yalnızca komut kancası çalıştırır. Tırnaklar hem cmd hem PowerShell için geçerli.
    static JsonObject CodexPermission(string key) => new()
    {
        ["type"] = "command",
        ["command"] = $"curl.exe -s -m {PermissionTimeout - 5} -X POST -H \"Content-Type: application/json\" -H \"{KeyHeader}: {key}\" --data-binary \"@-\" {CodexPermissionUrl}",
        ["timeout"] = PermissionTimeout
    };

    static bool OursPermission(JsonNode? node, string url) => UsesUrl(node, url)
        || (node is JsonObject obj && obj["url"] is JsonValue v && v.TryGetValue<string>(out var target) && target == url);

    static bool HasPermission(JsonObject hooks, JsonObject expected) => hooks[PermissionEvent] is JsonArray groups
        && groups.OfType<JsonObject>().Any(g => g["hooks"] is JsonArray list && list.Any(h => JsonNode.DeepEquals(h, expected)));

    static void AddPermission(JsonObject hooks, JsonObject hook, string url)
    {
        if (HasPermission(hooks, hook)) return;
        Remove(hooks, PermissionEvent, node => OursPermission(node, url)); // eski anahtarlı kanca
        if (!hooks.ContainsKey(PermissionEvent)) hooks.Add(PermissionEvent, new JsonArray());
        var groups = hooks[PermissionEvent] as JsonArray ?? throw new JsonException(Lang.F("{0} bir dizi olmalı.", PermissionEvent));
        groups.Add(new JsonObject { ["matcher"] = "", ["hooks"] = new JsonArray(hook) });
    }

    static JsonObject HooksOf(JsonObject root)
    {
        if (!root.ContainsKey("hooks")) root.Add("hooks", new JsonObject());
        return root["hooks"] as JsonObject ?? throw new JsonException(Lang.T("hooks bir nesne olmalı."));
    }

    public static bool IsCodexInstalled(string? json, string key) =>
        Parse(json)["hooks"] is JsonObject hooks && HasPermission(hooks, CodexPermission(key));

    public static string InstallCodex(string? json, string key)
    {
        var root = Parse(json);
        AddPermission(HooksOf(root), CodexPermission(key), CodexPermissionUrl);
        return root.ToJsonString(Options);
    }

    public static string UninstallCodex(string? json)
    {
        var root = Parse(json);
        if (root["hooks"] is JsonObject hooks)
        {
            Remove(hooks, PermissionEvent, node => OursPermission(node, CodexPermissionUrl));
            if (hooks.Count == 0) root.Remove("hooks");
        }
        return root.ToJsonString(Options);
    }

    public static bool IsInstalled(string? json, string key)
    {
        var root = Parse(json);
        return root["statusLine"] != null && root["hooks"] is JsonObject hooks
            && Events.All(name => hooks[name] is JsonArray groups && ContainsHook(groups))
            && HasPermission(hooks, ClaudePermission(key));
    }

    /// <summary>Kancaların bir kısmı var ama eksik ya da eski: güncellenmesi gerekir.</summary>
    public static bool NeedsUpdate(string? json, string key) => !IsInstalled(json, key)
        && Parse(json)["hooks"] is JsonObject hooks && (Events.Any(name => hooks[name] is JsonArray groups && ContainsHook(groups))
            || hooks[PermissionEvent] is JsonArray asks && asks.OfType<JsonObject>().Any(g => g["hooks"] is JsonArray list && list.Any(h => OursPermission(h, ClaudePermissionUrl))));

    public static string Install(string? json, string key) => Install(json, key, out _);

    public static string Install(string? json, string key, out bool keptForeignStatusLine)
    {
        var root = Parse(json);
        keptForeignStatusLine = root["statusLine"] != null && !UsesUrl(root["statusLine"], StatusUrl);
        root["statusLine"] ??= new JsonObject
        {
            ["type"] = "command",
            ["command"] = "curl -s -m 2 -X POST --data-binary @- " + StatusUrl + " || exit 0",
            ["padding"] = 0
        };
        var hooks = HooksOf(root);
        foreach (var name in Events)
        {
            if (!hooks.ContainsKey(name)) hooks.Add(name, new JsonArray());
            var groups = hooks[name] as JsonArray ?? throw new JsonException(Lang.F("{0} bir dizi olmalı.", name));
            if (ContainsHook(groups)) continue;
            groups.Add(new JsonObject
            {
                ["matcher"] = "",
                ["hooks"] = new JsonArray(new JsonObject { ["type"] = "command", ["command"] = Command, ["timeout"] = 3 })
            });
        }
        AddPermission(hooks, ClaudePermission(key), ClaudePermissionUrl);
        return root.ToJsonString(Options);
    }

    public static string Uninstall(string? json)
    {
        var root = Parse(json);
        if (UsesUrl(root["statusLine"], StatusUrl)) root.Remove("statusLine");
        if (root["hooks"] is JsonObject hooks && hooks.Count > 0)
        {
            foreach (var name in Events) Remove(hooks, name, Ours);
            Remove(hooks, PermissionEvent, node => OursPermission(node, ClaudePermissionUrl));
            if (hooks.Count == 0) root.Remove("hooks");
        }
        return root.ToJsonString(Options);
    }

    static void Remove(JsonObject hooks, string name, Func<JsonNode?, bool> ours)
    {
        if (hooks[name] is not JsonArray groups || groups.Count == 0) return;
        foreach (var group in groups.OfType<JsonObject>().ToArray())
        {
            if (group["hooks"] is not JsonArray commands || !commands.Any(ours)) continue;
            foreach (var command in commands.Where(ours).ToArray()) commands.Remove(command);
            if (commands.Count == 0 && group.All(p => p.Key == "hooks" || (p.Key == "matcher" && p.Value?.ToString() == "")))
                groups.Remove(group);
        }
        if (groups.Count == 0) hooks.Remove(name);
    }
}
