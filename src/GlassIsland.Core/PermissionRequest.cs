using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace GlassIsland.Core;

/// <summary>None: adadan karar verilmedi; araç kendi sorusunu sorar.</summary>
public enum PermissionAnswer { None, Allow, Deny }

/// <summary>Claude Code ya da Codex'in PermissionRequest kancasından gelen izin isteği.</summary>
/// <param name="Text">Adada gösterilen metin: aracın çalıştıracağı her şey, kısaltılmadan.</param>
/// <param name="Questions">Claude'un çoktan seçmeli soruları; izin isteğinde null.</param>
/// <param name="Input">tool_input'un ham hali; aynı işin bittiğini PostToolUse kancasından tanımak için.</param>
public sealed record PermissionRequest(string Source, string SessionId, string? AgentId, string Tool,
    string Text, string? Folder, string? TranscriptPath, string Input,
    IReadOnlyList<UserQuestion>? Questions = null)
{
    /// <summary>Bundan uzun istekler adada okunamaz; terminale bırakılır.</summary>
    public const int MaxText = 20_000;

    /// <summary>Yanıtı evet/hayır olmayan araçlar. Soru kendi kartıyla gelir, plan onayı terminalde kalır.</summary>
    public const string QuestionTool = "AskUserQuestion", PlanTool = "ExitPlanMode";

    /// <summary>Yalnızca açıklama ya da süre taşıyan alanlar; ne çalışacağını değiştirmez.</summary>
    static readonly string[] Harmless = ["description", "timeout"];

    /// <summary>İstek adadan yanıtlanabiliyorsa okur; okunamayan, uzun ya da soru soran istekler için false.</summary>
    public static bool TryParse(string source, string json, [NotNullWhen(true)] out PermissionRequest? request)
    {
        request = null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return false;
            string? Read(string key) => root.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            if (Read("hook_event_name") != "PermissionRequest") return false;
            var session = Read("session_id");
            var tool = Read("tool_name");
            if (string.IsNullOrWhiteSpace(session) || string.IsNullOrWhiteSpace(tool) || tool == PlanTool) return false;
            if (!root.TryGetProperty("tool_input", out var input) || input.ValueKind != JsonValueKind.Object) return false;
            IReadOnlyList<UserQuestion>? questions = null;
            if (tool == QuestionTool && (source != "Claude" || (questions = UserQuestion.Read(input)) == null)) return false;
            var text = questions != null ? string.Join("\n", questions.Select(q => q.Text)) : Visible(Describe(input));
            if (text.Length is 0 or > MaxText) return false;
            var folder = Read("cwd")?.TrimEnd('/', '\\').Split('/', '\\').LastOrDefault();
            request = new(source, session, Read("agent_id"), Visible(tool), text,
                string.IsNullOrWhiteSpace(folder) ? null : Visible(folder), Read("transcript_path"), input.GetRawText(), questions);
            return true;
        }
        catch (JsonException) { return false; }
        catch (InvalidOperationException) { return false; /* bozuk Unicode kaçışı */ }
    }

    static string Describe(JsonElement input)
    {
        var text = new StringBuilder();
        bool hasCommand = input.TryGetProperty("command", out var command) && command.ValueKind == JsonValueKind.String;
        if (hasCommand) text.Append(command.GetString());
        foreach (var field in input.EnumerateObject())
        {
            if (hasCommand && (field.Name == "command" || Harmless.Contains(field.Name))) continue;
            var value = field.Value.ValueKind == JsonValueKind.String ? field.Value.GetString()! : field.Value.GetRawText();
            if (text.Length > 0) text.Append('\n');
            text.Append(field.Name).Append(':').Append(value.Contains('\n') ? '\n' : ' ').Append(value);
        }
        return text.ToString();
    }

    /// <summary>Metni olduğundan farklı gösterebilen görünmez ve yön değiştiren karakterleri \uXXXX olarak yazar.</summary>
    static string Visible(string value)
    {
        var text = new StringBuilder(value.Length);
        foreach (var c in value.Replace("\r\n", "\n"))
        {
            bool hidden = c is not ('\n' or '\t') && char.GetUnicodeCategory(c) is UnicodeCategory.Control
                or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;
            if (hidden) text.Append("\\u").Append(((int)c).ToString("X4"));
            else text.Append(c);
        }
        return text.ToString();
    }

    /// <summary>Biten karta göre kancanın yanıtı.</summary>
    public static string Reply(PermissionTicket ticket, PermissionAnswer answer) =>
        ticket.Request.Questions == null ? Reply(answer)
        : answer == PermissionAnswer.Allow && ticket.Choices is { } choices ? UserQuestion.Reply(ticket.Request, choices) : "";

    /// <summary>Kancanın yanıtı. Boş metin "karar yok" demektir; araç normal sorusunu gösterir.</summary>
    public static string Reply(PermissionAnswer answer) => answer switch
    {
        PermissionAnswer.Allow => """{"hookSpecificOutput":{"hookEventName":"PermissionRequest","decision":{"behavior":"allow"}}}""",
        PermissionAnswer.Deny => """{"hookSpecificOutput":{"hookEventName":"PermissionRequest","decision":{"behavior":"deny","message":"Kullanıcı bu işlemi GlassIsland üzerinden reddetti."}}}""",
        _ => "",
    };
}
