namespace GlassIsland.Core;

public record MediaInfo(string Title, string Artist, bool IsPlaying);

public enum LevelKind { Volume, Brightness }

public enum IslandViewKind { Idle, Media, Ai, Battery, Level }

/// <summary>Ana görünümün yanında küçük baloncukta gösterilen ikinci etkinlik (müzik ya da başka bir yapay zeka).</summary>
/// <summary>Limits: müzik/video çalarken yanda gösterilen kalan limit halkaları.
/// Usage: limit bilgisi olmayan kaynaklar (bugünkü token ile gösterilir).</summary>
public record IslandSecondary(MediaInfo? Media = null, AiStatus? Ai = null, IReadOnlyList<SourceLimits>? Limits = null,
                              IReadOnlyList<SourceUsage>? Usage = null);

public record IslandView(
    IslandViewKind Kind,
    MediaInfo? Media = null,
    AiStatus? Ai = null,
    LevelKind Level = default,
    double Value = 0,
    bool Charging = false,
    IslandSecondary? Secondary = null,
    IReadOnlyList<SourceLimits>? Limits = null,
    IReadOnlyList<SourceUsage>? Usage = null,
    SystemStats? System = null);

/// <summary>Adada o an neyin görüneceğine karar verir. Öncelik: Level > Battery > Ai > Media > Idle.</summary>
public sealed class IslandStateMachine
{
    public static readonly TimeSpan LevelDuration = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan BatteryDuration = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan AiFinishedDuration = TimeSpan.FromSeconds(5);
    /// <summary>Güncelleme gelmeyen "çalışıyor" durumu bu süreden sonra düşer (gönderen kapanmış olabilir).</summary>
    public static readonly TimeSpan AiRunningTimeout = TimeSpan.FromMinutes(10);

    MediaInfo? _media;
    readonly Dictionary<string, AiStatus> _ai = new(StringComparer.OrdinalIgnoreCase);
    (LevelKind Kind, double Value, DateTime Until)? _level;
    (int Percent, bool Charging, DateTime Until)? _battery;
    readonly Dictionary<string, SourceLimits> _limits = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, SourceUsage> _usage = new(StringComparer.OrdinalIgnoreCase);
    SystemStats? _system;

    public void SetMedia(MediaInfo? media) => _media = media;
    /// <summary>Her kaynak (Claude, Codex, ...) kendi durumunu tutar; biri diğerini ezmez.</summary>
    public void SetAi(AiStatus status) => _ai[status.Source] = status;

    /// <summary>Kaynağın son bilinen abonelik limitleri (her görünüme eklenir; süresi geçen pencereler düşer).</summary>
    public void SetLimits(SourceLimits limits) => _limits[limits.Source] = limits;

    /// <summary>Kaynağın dönem kullanım özeti (bugün / 7 gün / 30 gün).</summary>
    public void SetUsage(SourceUsage usage) => _usage[usage.Source] = usage;

    public void SetSystemStats(SystemStats stats) => _system = stats;

    public void ShowLevel(LevelKind kind, double value, DateTime now) =>
        _level = (kind, Math.Clamp(value, 0, 1), now + LevelDuration);

    public void ShowBattery(int percent, bool charging, DateTime now) =>
        _battery = (Math.Clamp(percent, 0, 100), charging, now + BatteryDuration);

    public IslandView Current(DateTime now)
    {
        var limits = _limits.Values.Select(l => l.Live(now)).OfType<SourceLimits>()
                                   .OrderBy(l => l.Source, StringComparer.OrdinalIgnoreCase).ToList();
        var usage = _usage.Values.OrderBy(u => u.Source, StringComparer.OrdinalIgnoreCase).ToList();
        var view = Pick(now) with { Limits = limits, Usage = usage, System = _system };
        // Müzik/video çalarken bile limitler yanda küçük bir baloncukta görünsün.
        if (view.Kind == IslandViewKind.Media)
        {
            var noLimit = usage.Where(u => u.Today.Tokens > 0 &&
                                           !limits.Any(l => string.Equals(l.Source, u.Source, StringComparison.OrdinalIgnoreCase)))
                               .ToList();
            if (limits.Count > 0 || noLimit.Count > 0)
                view = view with { Secondary = new IslandSecondary(Limits: limits, Usage: noLimit) };
        }
        return view;
    }

    IslandView Pick(DateTime now)
    {
        if (_level is { } l && now < l.Until)
            return new IslandView(IslandViewKind.Level, Level: l.Kind, Value: l.Value);
        if (_battery is { } b && now < b.Until)
            return new IslandView(IslandViewKind.Battery, Value: b.Percent, Charging: b.Charging);
        var ais = ActiveAi(now);
        if (ais.Count > 0)
            return new IslandView(IslandViewKind.Ai, Ai: ais[0], Secondary: PickSecondary(ais));
        if (_media is { } m)
            return new IslandView(IslandViewKind.Media, Media: m);
        return new IslandView(IslandViewKind.Idle);
    }

    /// <summary>Gösterilebilecek yapay zeka durumları, öncelik sırasıyla:
    /// onay bekleyen > çalışan > son 5 sn içinde biten/hata veren; her grupta en yeni önce.</summary>
    List<AiStatus> ActiveAi(DateTime now)
    {
        bool Live(AiStatus a) => a.State is AiState.Running or AiState.Waiting
            ? now < a.UpdatedAt + AiRunningTimeout
            : now < a.UpdatedAt + AiFinishedDuration;
        static int Rank(AiState s) => s switch { AiState.Waiting => 0, AiState.Running => 1, _ => 2 };
        return _ai.Values.Where(Live).OrderBy(a => Rank(a.State)).ThenByDescending(a => a.UpdatedAt).ToList();
    }

    /// <summary>Baloncuk: başka bir kaynak hâlâ çalışıyor/bekliyorsa o; yoksa çalan müzik.</summary>
    IslandSecondary? PickSecondary(List<AiStatus> ais)
    {
        var other = ais.Skip(1).FirstOrDefault(a => a.State is AiState.Running or AiState.Waiting);
        if (other != null) return new IslandSecondary(Ai: other);
        if (_media is { IsPlaying: true } m) return new IslandSecondary(Media: m);
        return null;
    }
}
