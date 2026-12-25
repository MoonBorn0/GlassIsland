using System.Text;
using System.Text.Json;

namespace GlassIsland.Core;

public record TokenUsage(long Input, long Output, long CacheCreation, long CacheRead)
{
    public static readonly TokenUsage Zero = new(0, 0, 0, 0);
    public long Total => Input + Output + CacheCreation + CacheRead;
    /// <summary>Önbellekten tekrar okunanlar hariç: o oturumda yeni işlenen token.</summary>
    public long Fresh => Input + Output + CacheCreation;
}

/// <summary>Claude Code konuşma kaydı (JSONL) satırlarından token kullanımını toplar.</summary>
public static class ClaudeTranscript
{
    public static TokenUsage SumUsage(IEnumerable<string> lines)
    {
        var acc = new TranscriptAccumulator();
        foreach (var line in lines) acc.Add(line);
        return acc.Usage;
    }
}

/// <summary>Satırları parça parça ekleyerek toplam kullanımı tutar (büyük dosyaları baştan okumamak için).</summary>
public sealed class TranscriptAccumulator : ITranscript
{
    enum PlanSource { None, UpdatePlan, TodoWrite, Task }

    long _input, _output, _create, _read;
    readonly HashSet<string> _seen = new();
    readonly List<(string? Id, AiStep Step)> _steps = new();
    readonly Dictionary<string, string?> _pendingCreates = new();
    readonly Queue<string?> _unkeyedCreates = new();
    PlanSource _planSource;
    AiActivity _activity;
    /// <summary>Tur bitti: süren adım bitmiş gösterilir. Arka plandaki iş turu yeniden başlatırsa adım kaldığı yerden sürer.</summary>
    bool _ended;
    DateTime? _startedAt;
    AiProgress _progress = new(Array.Empty<AiStep>());

    public TokenUsage Usage => new(_input, _output, _create, _read);

    /// <summary>Oturumun şu anki görevi ve adımları (değişmez anlık görüntü).</summary>
    public AiProgress Progress => _progress;

    /// <summary>Son anlamlı kayıt Claude'un devam edeceğini gösteriyor mu (araç çağrısı ya da kullanıcı mesajı)?</summary>
    public bool Pending { get; private set; }

    /// <summary>Oturumun açıldığı klasörün adı (sonradan değişen çalışma klasörü değil).</summary>
    public string? Folder { get; private set; }

    /// <summary>Claude'un işi bitirirken yazdığı son metin; yeni istem gelince silinir.</summary>
    public string? LastMessage { get; private set; }

    /// <summary>Kullanıcı son işi yarıda kesti (ör. soruyu ya da izni Esc ile kapattı).</summary>
    public bool Interrupted { get; private set; }

    public void Add(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return;
            if (Str(root, "type") is not { } kind) return;
            var msg = root.Field("message");
            Folder ??= FolderName.Of(root.Field("cwd"));
            if (kind == "user")
            {
                Interrupted = IsInterrupt(msg);
                Pending = !Interrupted;
                LastMessage = null;
                HandleUser(root, msg);
                return;
            }
            if (kind != "assistant" || msg.ValueKind != JsonValueKind.Object) return;
            Pending = HasBlock(msg, "tool_use");
            bool endTurn = Str(msg, "stop_reason") == "end_turn";
            LastMessage = endTurn ? TextOf(msg) ?? LastMessage : null;
            HandleAssistant(msg, endTurn);
            if (msg.Field("usage") is not { ValueKind: JsonValueKind.Object } usage) return;
            // Claude Code aynı mesajı içerik parçası başına ayrı satıra yazar: kimliğe göre tekilleştir.
            if (Str(msg, "id") is { } id && !_seen.Add(id)) return;
            _input += Read(usage, "input_tokens");
            _output += Read(usage, "output_tokens");
            _create += Read(usage, "cache_creation_input_tokens");
            _read += Read(usage, "cache_read_input_tokens");
        }
        catch (JsonException) { /* yarım yazılmış ya da bozuk satır */ }
    }

    void HandleUser(JsonElement root, JsonElement msg)
    {
        if (_ended) { _ended = false; SyncProgress(); }
        bool hasToolResult = false, matchedCreate = false, hasUnkeyedResult = false;
        string? fallbackSubject = null;
        if (msg.Field("content") is { ValueKind: JsonValueKind.Array } content)
        {
            foreach (var b in content.EnumerateArray())
            {
                if (Str(b, "type") != "tool_result") continue;
                hasToolResult = true;
                if (Str(b, "tool_use_id") is { Length: > 0 } useId)
                {
                    if (_pendingCreates.Remove(useId, out var subj))
                    {
                        matchedCreate = true;
                        fallbackSubject ??= subj;
                    }
                }
                else hasUnkeyedResult = true;
            }
        }
        if (hasToolResult)
        {
            var task = root.Field("toolUseResult").Field("task");
            if (task.ValueKind == JsonValueKind.Object && (matchedCreate || hasUnkeyedResult))
            {
                if (!matchedCreate && _unkeyedCreates.Count > 0) fallbackSubject = _unkeyedCreates.Dequeue();
                ApplyCreatedTask(task, fallbackSubject);
                SyncProgress();
            }
            return;
        }
        if (!IsRealPrompt(root, msg, Interrupted)) return;
        _startedAt = ParseUtc(root.Field("timestamp"));
        _activity = AiActivity.None;
        _pendingCreates.Clear();
        _unkeyedCreates.Clear();
        if (_planSource != PlanSource.Task || _steps.All(s => s.Step.State == AiStepState.Done))
        {
            _steps.Clear();
            _planSource = PlanSource.None;
        }
        SyncProgress();
    }

    void ApplyCreatedTask(JsonElement task, string? fallbackSubject)
    {
        var taskId = IdStr(task, "id");
        var subject = Str(task, "subject") is { } s && !string.IsNullOrWhiteSpace(s) ? s.Trim()
            : fallbackSubject is { } fb && !string.IsNullOrWhiteSpace(fb) ? fb.Trim() : null;
        if (string.IsNullOrWhiteSpace(taskId) || subject == null) return;
        if (_planSource != PlanSource.Task)
        {
            _steps.Clear();
            _planSource = PlanSource.Task;
        }
        int existing = _steps.FindIndex(x => x.Id == taskId);
        if (existing >= 0) _steps[existing] = (taskId, _steps[existing].Step with { Text = subject });
        else _steps.Add((taskId, new AiStep(subject, AiStepState.Pending)));
    }

    void HandleAssistant(JsonElement msg, bool endTurn)
    {
        if (msg.Field("content") is { ValueKind: JsonValueKind.Array } content)
        {
            foreach (var b in content.EnumerateArray())
            {
                if (Str(b, "type") != "tool_use" || Str(b, "name") is not { } name) continue;
                var input = b.Field("input");
                if (name.EndsWith("update_plan", StringComparison.Ordinal))
                    ApplyUpdatePlan(input);
                else if (name == "TodoWrite")
                    ApplyReplaceSteps(input.Field("todos"), PlanSource.TodoWrite);
                else if (name == "TaskCreate")
                {
                    var subject = Str(input, "subject");
                    if (Str(b, "id") is { Length: > 0 } useId) _pendingCreates[useId] = subject;
                    else _unkeyedCreates.Enqueue(subject);
                }
                else if (name == "TaskUpdate")
                    ApplyTaskUpdate(input);
                else
                    _activity = ActivityFor(name);
            }
        }
        _ended = endTurn && _planSource == PlanSource.UpdatePlan;
        SyncProgress();
    }

    void ApplyUpdatePlan(JsonElement input)
    {
        if (input.ValueKind != JsonValueKind.Object) return;
        if (input.Field("items") is { ValueKind: JsonValueKind.Array } items)
        {
            ApplyReplaceSteps(items, PlanSource.UpdatePlan);
            return;
        }
        if (IsTrue(input, "advance"))
        {
            for (int i = 0; i < _steps.Count; i++)
                if (_steps[i].Step.State == AiStepState.Active)
                    _steps[i] = (_steps[i].Id, _steps[i].Step with { State = AiStepState.Done });
            for (int i = 0; i < _steps.Count; i++)
                if (_steps[i].Step.State == AiStepState.Pending)
                {
                    _steps[i] = (_steps[i].Id, _steps[i].Step with { State = AiStepState.Active });
                    break;
                }
            return;
        }
        if (input.Field("done") is { ValueKind: JsonValueKind.Array } done)
        {
            foreach (var item in done.EnumerateArray())
                if (item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out int n) && n >= 1 && n <= _steps.Count)
                    _steps[n - 1] = (_steps[n - 1].Id, _steps[n - 1].Step with { State = AiStepState.Done });
        }
        if (input.Field("start") is { ValueKind: JsonValueKind.Number } start && start.TryGetInt32(out int s) && s >= 1 && s <= _steps.Count)
        {
            int target = s - 1;
            for (int i = 0; i < _steps.Count; i++)
                if (i != target && _steps[i].Step.State == AiStepState.Active)
                    _steps[i] = (_steps[i].Id, _steps[i].Step with { State = AiStepState.Pending });
            _steps[target] = (_steps[target].Id, _steps[target].Step with { State = AiStepState.Active });
        }
    }

    void ApplyReplaceSteps(JsonElement array, PlanSource source)
    {
        if (array.ValueKind != JsonValueKind.Array) return;
        _steps.Clear();
        _planSource = source;
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var text = Str(item, "content");
            if (string.IsNullOrWhiteSpace(text)) continue;
            var state = ParseStepState(Str(item, "status")) ?? AiStepState.Pending;
            _steps.Add((null, new AiStep(text.Trim(), state)));
        }
    }

    void ApplyTaskUpdate(JsonElement input)
    {
        if (input.ValueKind != JsonValueKind.Object) return;
        if (IdStr(input, "taskId") is not { Length: > 0 } taskId || Str(input, "status") is not { } status) return;
        int idx = _steps.FindIndex(s => s.Id == taskId);
        if (idx < 0) return;
        if (status == "deleted") { _steps.RemoveAt(idx); return; }
        if (ParseStepState(status) is { } state)
            _steps[idx] = (_steps[idx].Id, _steps[idx].Step with { State = state });
    }

    void SyncProgress()
    {
        var steps = _steps.Select(s => _ended && s.Step.State == AiStepState.Active ? s.Step with { State = AiStepState.Done } : s.Step).ToArray();
        if (_progress.Activity == _activity && _progress.StartedAt == _startedAt && _progress.Steps.SequenceEqual(steps))
            return;
        _progress = new(steps, _activity, _startedAt);
    }

    static bool IsRealPrompt(JsonElement root, JsonElement msg, bool interrupted)
    {
        if (interrupted || IsTrue(root, "isMeta") || IsTrue(root, "isCompactSummary") || IsTrue(root, "isSidechain"))
            return false;
        var origin = root.Field("origin");
        if (origin.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null))
            return origin.ValueKind == JsonValueKind.Object && Str(origin, "kind") == "human";
        return FirstText(msg) is { Length: > 0 } text && text[0] != '<';
    }

    static string? FirstText(JsonElement msg)
    {
        var content = msg.Field("content");
        if (content.ValueKind == JsonValueKind.String) return content.GetString();
        if (content.ValueKind != JsonValueKind.Array) return null;
        foreach (var b in content.EnumerateArray())
            if (Str(b, "type") == "text" && Str(b, "text") is { } text) return text;
        return null;
    }

    static AiStepState? ParseStepState(string? status) => status switch
    {
        "pending" => AiStepState.Pending,
        "in_progress" => AiStepState.Active,
        "completed" => AiStepState.Done,
        _ => null,
    };

    static AiActivity ActivityFor(string tool) => tool switch
    {
        "Read" or "Grep" or "Glob" or "WebFetch" or "WebSearch" => AiActivity.Reading,
        "Edit" or "Write" or "NotebookEdit" => AiActivity.Editing,
        "Bash" or "PowerShell" => AiActivity.Command,
        _ => AiActivity.None,
    };

    static DateTime? ParseUtc(JsonElement e) =>
        e.ValueKind == JsonValueKind.String && e.TryGetDateTimeOffset(out var stamp) ? stamp.UtcDateTime : null;

    static string? Str(JsonElement obj, string key) =>
        obj.Field(key) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;

    static string? IdStr(JsonElement obj, string key) => obj.Field(key) switch
    {
        { ValueKind: JsonValueKind.String } s => s.GetString(),
        { ValueKind: JsonValueKind.Number } n => n.GetRawText(),
        _ => null,
    };

    static bool IsTrue(JsonElement obj, string key) => obj.Field(key).ValueKind == JsonValueKind.True;

    static long Read(JsonElement usage, string name) =>
        usage.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : 0;

    static bool HasBlock(JsonElement msg, string blockType)
    {
        if (msg.Field("content") is not { ValueKind: JsonValueKind.Array } content) return false;
        foreach (var b in content.EnumerateArray())
            if (Str(b, "type") == blockType) return true;
        return false;
    }

    static string? TextOf(JsonElement msg)
    {
        if (msg.Field("content") is not { ValueKind: JsonValueKind.Array } content) return null;
        var parts = content.EnumerateArray().Select(b => b.Field("text")).Where(t => t.ValueKind == JsonValueKind.String).Select(t => t.GetString());
        var text = string.Join("\n\n", parts);
        return text.Length > 0 ? text : null;
    }

    static bool IsInterrupt(JsonElement msg)
    {
        var content = msg.Field("content");
        if (content.ValueKind == JsonValueKind.String) return content.GetString()!.StartsWith("[Request interrupted", StringComparison.Ordinal);
        if (content.ValueKind != JsonValueKind.Array) return false;
        foreach (var b in content.EnumerateArray())
            if (Str(b, "text") is { } text && text.StartsWith("[Request interrupted", StringComparison.Ordinal))
                return true;
        return false;
    }
}

/// <summary>Bir kayıt dosyasını parça parça okur: yalnızca tamamlanmış satırları işler, kısalırsa baştan başlar.</summary>
public sealed class TranscriptFile : TranscriptFile<TranscriptAccumulator>
{
    public TokenUsage Usage => Data.Usage;
    public bool Pending => Data.Pending;
}

public interface ITranscript
{
    void Add(string line);
    void AddUtf8(ReadOnlyMemory<byte> line) => Add(Encoding.UTF8.GetString(line.Span).TrimEnd('\r'));
}

public class TranscriptFile<T> where T : ITranscript, new()
{
    public T Data { get; private set; } = new();
    long _offset;
    public long Length { get; private set; }

    public void Poll(Stream stream, byte[]? readBuffer = null)
    {
        var length = stream.Length;
        if (length < Length || length < _offset) { Data = new T(); _offset = 0; }
        if (length == _offset) { Length = length; return; }
        stream.Position = _offset;
        var buffer = readBuffer ?? new byte[1 << 20];
        using var pending = new MemoryStream();
        int n;
        while ((n = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            int start = 0;
            while (start < n)
            {
                int i = Array.IndexOf(buffer, (byte)'\n', start, n - start);
                if (i < 0) break;
                long size = pending.Length + i - start;
                if (pending.Length == 0) Data.AddUtf8(buffer.AsMemory(start, i - start));
                else
                {
                    pending.Write(buffer, start, i - start);
                    Data.AddUtf8(pending.GetBuffer().AsMemory(0, (int)pending.Length));
                }
                _offset += size + 1;
                pending.SetLength(0);
                start = i + 1;
            }
            pending.Write(buffer, start, n - start); // yarım satır: bir sonraki okumada tamamlanır
        }
        Length = length;
    }
}

/// <summary>Ana oturum dosyası ile onun alt ajan (subagents) dosyalarını aynı oturum altında toplar.</summary>
public static class ClaudeSessionKey
{
    public static string For(string path)
    {
        var dir = Path.GetDirectoryName(path) ?? "";
        if (string.Equals(Path.GetFileName(dir), "subagents", StringComparison.OrdinalIgnoreCase))
            return Path.GetDirectoryName(dir) ?? dir;
        return Path.Combine(dir, Path.GetFileNameWithoutExtension(path));
    }
}
