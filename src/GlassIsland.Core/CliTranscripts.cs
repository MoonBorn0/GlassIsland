using System.Text.Json;

namespace GlassIsland.Core;

public sealed class CodexTranscript : ITranscript
{
    public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(2);
    public long Tokens { get; private set; }
    public AiState? State { get; private set; }
    public SourceLimits? Limits { get; private set; }
    /// <summary>Oturumun açıldığı klasörün adı.</summary>
    public string? Folder { get; private set; }
    /// <summary>Biten işin son mesajı.</summary>
    public string? LastMessage { get; private set; }
    /// <summary>Oturumun şu anki işi (adımlar boş; başlangıç ve kısa durum).</summary>
    public AiProgress Progress => _progress;
    DateTime? _lastLine;
    DateTime? _completed;
    DateTime? _startedAt;
    AiActivity _activity;
    AiProgress _progress = new(Array.Empty<AiStep>());
    bool _newCompletion;

    public void Add(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            var time = root.Field("timestamp");
            _lastLine = time.ValueKind == JsonValueKind.String && time.TryGetDateTimeOffset(out var stamp)
                ? stamp.UtcDateTime : null;
            if (root.Field("type") is not { ValueKind: JsonValueKind.String } type) return;
            var payload = root.Field("payload");
            if (type.ValueEquals("session_meta")) { Folder ??= FolderName.Of(payload.Field("cwd")); return; }
            if (type.ValueEquals("response_item"))
            {
                if (payload.Field("type") is { ValueKind: JsonValueKind.String } rtype
                    && (rtype.ValueEquals("custom_tool_call") || rtype.ValueEquals("function_call"))
                    && !(payload.Field("name") is { ValueKind: JsonValueKind.String } name && name.ValueEquals("wait")))
                {
                    _activity = AiActivity.Command;
                    SyncProgress();
                }
                return;
            }
            if (!type.ValueEquals("event_msg")) return;
            if (payload.Field("type") is not { ValueKind: JsonValueKind.String } etype) return;
            switch (etype.GetString())
            {
                case "task_started":
                    State = AiState.Running;
                    LastMessage = null;
                    _newCompletion = false;
                    _startedAt = _lastLine;
                    _activity = AiActivity.None;
                    SyncProgress();
                    break;
                case "item_completed":
                    if (payload.Field("item").Field("type") is { ValueKind: JsonValueKind.String } itemType)
                    {
                        var next = itemType.GetString() switch
                        {
                            "FileChange" => AiActivity.Editing,
                            "CommandExecution" => AiActivity.Command,
                            _ => (AiActivity?)null,
                        };
                        if (next is { } activity) { _activity = activity; SyncProgress(); }
                    }
                    break;
                case "task_complete":
                    State = payload.Field("error").ValueKind is JsonValueKind.Null or JsonValueKind.Undefined
                        ? AiState.Done : AiState.Error;
                    _completed = _lastLine;
                    LastMessage = payload.Field("last_agent_message") is { ValueKind: JsonValueKind.String } text ? text.GetString() : null;
                    _newCompletion = true;
                    break;
                case "token_count":
                    if (_lastLine is { } at && payload.Field("rate_limits") is { ValueKind: JsonValueKind.Object } rates)
                        ReadLimits(rates, at);
                    var usage = payload.Field("info").Field("total_token_usage");
                    if (usage.ValueKind == JsonValueKind.Object)
                        Tokens = usage.Number("input_tokens") - usage.Number("cached_input_tokens") + usage.Number("output_tokens");
                    break;
            }
        }
        catch (JsonException) { }
        catch (InvalidOperationException) { }
    }

    void SyncProgress()
    {
        if (_progress.Activity == _activity && _progress.StartedAt == _startedAt) return;
        _progress = new(Array.Empty<AiStep>(), _activity, _startedAt);
    }

    void ReadLimits(JsonElement rates, DateTime at)
    {
        if (Limits != null && at < Limits.UpdatedAt) return;
        LimitWindow? five = null, week = null;
        foreach (var item in new[] { rates.Field("primary"), rates.Field("secondary") })
        {
            if (item.Window("used_percent") is not { } window) continue;
            switch (item.Number("window_minutes"))
            {
                case 300: five = window; break;
                case 10080: week = window; break;
            }
        }
        if (five != null || week != null) Limits = new("Codex", five, week, at);
    }

    /// <summary>Oturum listesindeki satır; henüz iş verilmediyse null.</summary>
    public AiSession? ReadSession(string id, DateTime lastWrite, DateTime now)
    {
        if (State is not { } state) return null;
        var last = _lastLine ?? lastWrite;
        if (state == AiState.Running && now - last > Timeout) state = AiState.Done; // sessizce kapanmış
        return new("Codex", id, Folder, state, last, LastMessage, Progress: _progress);
    }

    public AiStatus? ReadStatus(DateTime lastWrite, DateTime now)
    {
        var last = _lastLine ?? lastWrite;
        if (State == AiState.Running && now - last <= Timeout)
            return new("Codex", AiState.Running, Lang.T("Codex çalışıyor"), Tokens, last);
        if (!_newCompletion) return null;
        _newCompletion = false;
        var end = _completed ?? lastWrite;
        if (now - end >= IslandStateMachine.AiFinishedDuration) return null;
        return new("Codex", State!.Value, State == AiState.Error ? Lang.T("Codex: hata") : Lang.T("Codex bitti"), Tokens, end);
    }
}

public sealed class GeminiTranscript : ITranscript
{
    public static readonly TimeSpan ActiveWindow = TimeSpan.FromSeconds(20);
    public long Tokens { get; private set; }

    public AiStatus? ReadStatus(DateTime lastWrite, DateTime now) => now - lastWrite < ActiveWindow
        ? new("Gemini", AiState.Running, Lang.T("Gemini çalışıyor"), Tokens, lastWrite) : null;

    public void Add(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.Field("type").ValueEquals("PLANNER_RESPONSE"))
                Tokens += root.Number("input_tokens") + root.Number("output_tokens");
        }
        catch (JsonException) { }
        catch (InvalidOperationException) { }
    }
}

static class FolderName
{
    public static string? Of(JsonElement path) => path.ValueKind == JsonValueKind.String
        && path.GetString()!.TrimEnd('/', '\\').Split('/', '\\').Last() is { Length: > 0 } name ? name : null;
}

static class TranscriptFields
{
    public static LimitWindow? Window(this JsonElement obj, string percentKey)
    {
        if (obj.Field(percentKey) is not { ValueKind: JsonValueKind.Number } p ||
            !p.TryGetDouble(out var used) || !double.IsFinite(used) || used < 0 ||
            obj.Field("resets_at") is not { ValueKind: JsonValueKind.Number } r ||
            !r.TryGetInt64(out var seconds) || seconds < DateTimeOffset.MinValue.ToUnixTimeSeconds() ||
            seconds > DateTimeOffset.MaxValue.ToUnixTimeSeconds()) return null;
        return new(used, DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime);
    }

    public static JsonElement Field(this JsonElement obj, string key) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(key, out var value) ? value : default;

    public static long Number(this JsonElement obj, string key) =>
        obj.Field(key) is { ValueKind: JsonValueKind.Number } n && n.TryGetInt64(out var value) ? value : 0;
}

public sealed class CliActivityTracker(string source)
{
    bool _running;

    public AiStatus? Update(IEnumerable<AiStatus> sessions, DateTime now)
    {
        var all = sessions.ToList();
        var active = all.Where(s => s.State == AiState.Running).ToList();
        bool wasRunning = _running;
        _running = active.Count > 0;
        if (_running)
        {
            var suffix = active.Count > 1 ? Lang.F(" ({0} oturum)", active.Count) : "";
            return new(source, AiState.Running, Lang.F("{0} çalışıyor", source) + suffix,
                active.Sum(s => s.Tokens), active.Max(s => s.UpdatedAt));
        }
        if (all.Count > 0) return all.MaxBy(s => s.UpdatedAt);
        if (!wasRunning) return null;

        // Codex sessizce kapandıysa başarı bildirimi göstermeden eski durumu düşür.
        var end = source == "Codex" ? now - IslandStateMachine.AiFinishedDuration : now;
        return new(source, AiState.Done, Lang.F("{0} bitti", source), null, end);
    }
}
