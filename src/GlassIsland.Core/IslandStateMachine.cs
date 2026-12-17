namespace GlassIsland.Core;

public record MediaInfo(string Title, string Artist, bool IsPlaying);

public enum LevelKind { Volume, Brightness }

public enum IslandViewKind { Idle, Media, Ai, Battery, Level }

public record IslandView(
    IslandViewKind Kind,
    MediaInfo? Media = null,
    AiStatus? Ai = null,
    LevelKind Level = default,
    double Value = 0,
    bool Charging = false);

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

    public void SetMedia(MediaInfo? media) => _media = media;
    /// <summary>Her kaynak (Claude, Codex, ...) kendi durumunu tutar; biri diğerini ezmez.</summary>
    public void SetAi(AiStatus status) => _ai[status.Source] = status;

    public void ShowLevel(LevelKind kind, double value, DateTime now) =>
        _level = (kind, Math.Clamp(value, 0, 1), now + LevelDuration);

    public void ShowBattery(int percent, bool charging, DateTime now) =>
        _battery = (Math.Clamp(percent, 0, 100), charging, now + BatteryDuration);

    public IslandView Current(DateTime now)
    {
        if (_level is { } l && now < l.Until)
            return new IslandView(IslandViewKind.Level, Level: l.Kind, Value: l.Value);
        if (_battery is { } b && now < b.Until)
            return new IslandView(IslandViewKind.Battery, Value: b.Percent, Charging: b.Charging);
        if (PickAi(now) is { } ai)
            return new IslandView(IslandViewKind.Ai, Ai: ai);
        if (_media is { } m)
            return new IslandView(IslandViewKind.Media, Media: m);
        return new IslandView(IslandViewKind.Idle);
    }

    AiStatus? PickAi(DateTime now)
    {
        // Önce en son güncellenen "çalışıyor", yoksa son 5 sn içinde biten/hata veren.
        var running = _ai.Values.Where(a => a.State == AiState.Running && now < a.UpdatedAt + AiRunningTimeout)
                                .OrderByDescending(a => a.UpdatedAt).FirstOrDefault();
        if (running != null) return running;
        return _ai.Values.Where(a => a.State != AiState.Running && now < a.UpdatedAt + AiFinishedDuration)
                         .OrderByDescending(a => a.UpdatedAt).FirstOrDefault();
    }
}
