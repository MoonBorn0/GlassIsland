using System.Text;
using System.Text.Json;

namespace GlassIsland.Core;

/// <summary>Tek bir kayıt dosyasındaki kullanımı yerel takvim günlerine ayırır.</summary>
public abstract class DailyUsage(TimeZoneInfo zone, string timestamp = "timestamp") : ITranscript
{
    readonly Dictionary<DateOnly, PeriodUsage> _days = new();
    public IReadOnlyDictionary<DateOnly, PeriodUsage> Days => _days;
    protected abstract ReadOnlySpan<byte> Marker { get; }
    protected abstract void Read(JsonElement root, DateOnly day);

    public void Add(string line) => AddUtf8(Encoding.UTF8.GetBytes(line));

    public void AddUtf8(ReadOnlyMemory<byte> line)
    {
        // Büyük araç çıktılarının çoğunu JSON ayrıştırmadan geç.
        if (line.Span.IndexOf(Marker) < 0) return;
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            var time = root.Field(timestamp);
            if (time.ValueKind != JsonValueKind.String || !time.TryGetDateTimeOffset(out var at)) return;
            Read(root, DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, zone).DateTime));
        }
        catch (JsonException) { /* bozuk satır */ }
    }

    protected void Count(DateOnly day, PeriodUsage usage) =>
        _days[day] = Sum(_days.GetValueOrDefault(day, PeriodUsage.Zero), usage);

    static PeriodUsage Sum(PeriodUsage a, PeriodUsage b) =>
        new(a.Tokens + b.Tokens, a.CostUsd == null && b.CostUsd == null ? null : (a.CostUsd ?? 0) + (b.CostUsd ?? 0));

    public static SourceUsage Summary(string source, IEnumerable<DailyUsage> files, DateTime localNow)
    {
        var today = DateOnly.FromDateTime(localNow);
        var daily = PeriodUsage.Zero;
        var week = PeriodUsage.Zero;
        var month = PeriodUsage.Zero;
        var seen = new HashSet<string>();
        foreach (var file in files)
        {
            foreach (var (day, usage) in file.Days) Include(day, usage);
            // Aynı mesaj başka bir oturum dosyasına da kopyalanmış olabilir.
            if (file is ClaudeDailyUsage claude)
                foreach (var (id, entry) in claude.Messages)
                    if (!seen.Add(id)) Include(entry.Day, new(-entry.Usage.Tokens, -entry.Usage.CostUsd));
        }
        return new(source, daily, week, month, localNow);

        void Include(DateOnly day, PeriodUsage usage)
        {
            int age = today.DayNumber - day.DayNumber;
            if (age is < 0 or >= 30) return;
            month = Sum(month, usage);
            if (age < 7) week = Sum(week, usage);
            if (age == 0) daily = Sum(daily, usage);
        }
    }
}

public sealed class ClaudeDailyUsage(TimeZoneInfo zone) : DailyUsage(zone)
{
    public ClaudeDailyUsage() : this(TimeZoneInfo.Local) { }
    internal readonly Dictionary<string, (DateOnly Day, PeriodUsage Usage)> Messages = new();
    protected override ReadOnlySpan<byte> Marker => "\"usage\""u8;

    protected override void Read(JsonElement root, DateOnly day)
    {
        if (root.Field("type") is not { ValueKind: JsonValueKind.String } type || !type.ValueEquals("assistant")) return;
        var message = root.Field("message");
        var usage = message.Field("usage");
        if (usage.ValueKind != JsonValueKind.Object) return;
        long input = usage.Number("input_tokens"), output = usage.Number("output_tokens");
        long writes = usage.Number("cache_creation_input_tokens");
        decimal? cost = null;
        if (message.Field("model") is { ValueKind: JsonValueKind.String } model && ModelPrices.TryGet(model.GetString(), out var price))
        {
            var cache = usage.Field("cache_creation");
            long hour = cache.Number("ephemeral_1h_input_tokens");
            long shortLived = cache.Field("ephemeral_5m_input_tokens").ValueKind == JsonValueKind.Number
                ? cache.Number("ephemeral_5m_input_tokens") : writes - hour;
            cost = price.Cost(input, output, shortLived, hour, usage.Number("cache_read_input_tokens"));
        }
        var entry = new PeriodUsage(input + output + writes, cost);
        if (message.Field("id") is { ValueKind: JsonValueKind.String } id && !Messages.TryAdd(id.GetString()!, (day, entry))) return;
        Count(day, entry);
    }
}

public sealed class CodexDailyUsage(TimeZoneInfo zone) : DailyUsage(zone)
{
    public CodexDailyUsage() : this(TimeZoneInfo.Local) { }
    long _previous;
    protected override ReadOnlySpan<byte> Marker => "\"token_count\""u8;

    protected override void Read(JsonElement root, DateOnly day)
    {
        var payload = root.Field("payload");
        if (root.Field("type") is not { ValueKind: JsonValueKind.String } type || !type.ValueEquals("event_msg") ||
            payload.Field("type") is not { ValueKind: JsonValueKind.String } kind || !kind.ValueEquals("token_count")) return;
        var usage = payload.Field("info").Field("total_token_usage");
        if (usage.ValueKind != JsonValueKind.Object) return;
        long total = usage.Number("input_tokens") - usage.Number("cached_input_tokens") + usage.Number("output_tokens");
        if (total > _previous) Count(day, new(total - _previous, null));
        _previous = total;
    }
}

public sealed class GeminiDailyUsage(TimeZoneInfo zone) : DailyUsage(zone, "created_at")
{
    public GeminiDailyUsage() : this(TimeZoneInfo.Local) { }
    protected override ReadOnlySpan<byte> Marker => "\"PLANNER_RESPONSE\""u8;

    protected override void Read(JsonElement root, DateOnly day)
    {
        if (root.Field("type") is { ValueKind: JsonValueKind.String } type && type.ValueEquals("PLANNER_RESPONSE"))
            Count(day, new(root.Number("input_tokens") + root.Number("output_tokens"), null));
    }
}
