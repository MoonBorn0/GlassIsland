using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace GlassIsland.Core;

public record ClaudeHook(string SessionId, string Event, string? TranscriptPath = null,
    string? NotificationType = null, string? Message = null,
    string? AgentId = null, string? Tool = null, string? Input = null, string? LastMessage = null)
{
    public static bool TryParse(string json, [NotNullWhen(true)] out ClaudeHook? hook)
    {
        hook = null;
        if (string.IsNullOrWhiteSpace(json)) return false;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return false;
            string? Read(string key) => root.TryGetProperty(key, out var v) ? v.GetString() : null;
            var id = Read("session_id");
            var name = Read("hook_event_name");
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name)) return false;
            hook = new(id, name, Read("transcript_path"), Read("notification_type"), Read("message"),
                Read("agent_id"), Read("tool_name"), root.TryGetProperty("tool_input", out var input) ? input.GetRawText() : null,
                Read("last_assistant_message"));
            return true;
        }
        catch (JsonException) { return false; }
        catch (InvalidOperationException) { return false; }
    }
}

public static class ClaudeStatusLine
{
    public static string Parse(string json, DateTime now, out SourceLimits? limits)
    {
        limits = null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var rates = root.Field("rate_limits");
            var five = rates.Field("five_hour").Window("used_percentage");
            var week = rates.Field("seven_day").Window("used_percentage");
            if (five != null || week != null)
            {
                limits = new("Claude", five, week, now);
                return "Claude " + LimitFormatter.Summary(limits, now);
            }
            var model = root.Field("model").Field("display_name");
            return model.ValueKind == JsonValueKind.String ? model.GetString()!.ReplaceLineEndings(" ") : "";
        }
        catch (JsonException) { return ""; }
    }
}

public sealed class ClaudeHookTracker
{
    readonly Dictionary<string, (DateTime Since, string? Path)> _waiting = new();
    readonly Dictionary<string, DateTime> _stopped = new();
    readonly Dictionary<string, long> _windows = new();
    readonly Dictionary<string, string> _messages = new();
    long _lastWindow;

    public long FocusWindow => _waiting.OrderByDescending(w => w.Value.Since)
        .Select(w => _windows.GetValueOrDefault(w.Key)).FirstOrDefault(h => h != 0, _lastWindow);

    public void Apply(ClaudeHook hook, DateTime now, long window = 0)
    {
        var id = hook.SessionId;
        switch (hook.Event)
        {
            case "Notification":
                if (hook.NotificationType == "permission_prompt" ||
                    (hook.NotificationType == null && hook.Message?.Contains("permission", StringComparison.OrdinalIgnoreCase) == true))
                {
                    _waiting[id] = (now, hook.TranscriptPath);
                    _stopped.Remove(id);
                }
                return;
            case "UserPromptSubmit":
                if (window != 0) _lastWindow = _windows[id] = window;
                _stopped.Remove(id);
                _messages.Remove(id);
                break;
            case "PreToolUse":
            case "PostToolUse":
                _stopped.Remove(id);
                break;
            case "Stop":
                _stopped[id] = now;
                if (hook.LastMessage != null) _messages[id] = hook.LastMessage;
                break;
            case "SessionEnd":
                _windows.Remove(id);
                _messages.Remove(id);
                break;
            case "SubagentStop":
                break;
            default: return;
        }
        _waiting.Remove(id);
    }

    /// <summary>İzin adadan yanıtlandı: araç uzun sürse de oturum artık onay beklemiyor.</summary>
    public void Answered(string id) => _waiting.Remove(id);

    /// <summary>Oturumun son istem yazılan penceresi; bilinmiyorsa 0.</summary>
    public long WindowOf(string id) => _windows.GetValueOrDefault(id);

    /// <summary>Stop kancasının verdiği son mesaj; yeni istem yazılınca silinir.</summary>
    public string? MessageOf(string id) => _messages.GetValueOrDefault(id);

    public bool IsStopped(string id) => _stopped.ContainsKey(id);

    public IEnumerable<string> Waiting => _waiting.Keys;

    public void Refresh(DateTime now, Func<string, string?, DateTime?> lastWrite)
    {
        foreach (var (id, entry) in _waiting)
            if (now - entry.Since >= IslandStateMachine.AiRunningTimeout ||
                lastWrite(id, entry.Path) > entry.Since.AddSeconds(3))
                _waiting.Remove(id);

        // Stop sonrasında kayda eklenen son satırlar oturumu tekrar başlatmasın.
        foreach (var (id, stopped) in _stopped)
            if (now - stopped >= ClaudeActivityTracker.PendingWindow)
                _stopped.Remove(id);
    }
}
