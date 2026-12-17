using System.Text.Json;

namespace GlassIsland.Core;

public sealed class CodexTranscript : ITranscript
{
    public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(2);
    public long Tokens { get; private set; }
    public AiState? State { get; private set; }
    DateTime? _lastLine;
    DateTime? _completed;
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
            if (root.Field("type") is not { ValueKind: JsonValueKind.String } type || !type.ValueEquals("event_msg")) return;
            var payload = root.Field("payload");
            switch (payload.Field("type").GetString())
            {
                case "task_started":
                    State = AiState.Running;
                    _newCompletion = false;
                    break;
                case "task_complete":
                    State = payload.Field("error").ValueKind is JsonValueKind.Null or JsonValueKind.Undefined
                        ? AiState.Done : AiState.Error;
                    _completed = _lastLine;
                    _newCompletion = true;
                    break;
                case "token_count":
                    var usage = payload.Field("info").Field("total_token_usage");
                    if (usage.ValueKind == JsonValueKind.Object)
                        Tokens = usage.Number("input_tokens") - usage.Number("cached_input_tokens") + usage.Number("output_tokens");
                    break;
            }
        }
        catch (JsonException) { }
        catch (InvalidOperationException) { }
    }

    public AiStatus? ReadStatus(DateTime lastWrite, DateTime now)
    {
        var last = _lastLine ?? lastWrite;
        if (State == AiState.Running && now - last <= Timeout)
            return new("Codex", AiState.Running, "Codex çalışıyor", Tokens, last);
        if (!_newCompletion) return null;
        _newCompletion = false;
        var end = _completed ?? lastWrite;
        if (now - end >= IslandStateMachine.AiFinishedDuration) return null;
        return new("Codex", State!.Value, State == AiState.Error ? "Codex: hata" : "Codex bitti", Tokens, end);
    }
}

public sealed class GeminiTranscript : ITranscript
{
    public static readonly TimeSpan ActiveWindow = TimeSpan.FromSeconds(20);
    public long Tokens { get; private set; }

    public AiStatus? ReadStatus(DateTime lastWrite, DateTime now) => now - lastWrite < ActiveWindow
        ? new("Gemini", AiState.Running, "Gemini çalışıyor", Tokens, lastWrite) : null;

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

static class TranscriptFields
{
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
            var suffix = active.Count > 1 ? $" ({active.Count} oturum)" : "";
            return new(source, AiState.Running, source + " çalışıyor" + suffix,
                active.Sum(s => s.Tokens), active.Max(s => s.UpdatedAt));
        }
        if (all.Count > 0) return all.MaxBy(s => s.UpdatedAt);
        if (!wasRunning) return null;

        // Codex sessizce kapandıysa başarı bildirimi göstermeden eski durumu düşür.
        var end = source == "Codex" ? now - IslandStateMachine.AiFinishedDuration : now;
        return new(source, AiState.Done, source + " bitti", null, end);
    }
}
