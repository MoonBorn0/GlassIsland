namespace GlassIsland.Core;

/// <summary>Öndeki tam ekran uygulama oyun mu?</summary>
public static class GameDetector
{
    static readonly string[] Folders = [@"\steamapps\common\", @"\Epic Games\", @"\EpicGames\", @"\Riot Games\", @"\XboxGames\", @"\EA Games\", @"\GOG Games\"];

    /// <param name="known">Windows'un (Game Bar) oyun olarak tanıdığı exe yolları.</param>
    /// <param name="exclusive">Uygulama ekranı tek başına kullanıyor (Direct3D tam ekran).</param>
    public static bool IsGame(string? exe, IReadOnlySet<string> known, bool exclusive) =>
        exclusive || exe != null && (known.Contains(exe) || Folders.Any(f => exe.Contains(f, StringComparison.OrdinalIgnoreCase)));
}

public enum GameChange { None, Started, Ended }

/// <summary>Oyun oturumu: oyundan kısa süreliğine çıkmak (Alt+Tab) oturumu bitirmez, oyunun kapanması hemen bitirir.</summary>
public sealed class GameSession
{
    public static readonly TimeSpan Away = TimeSpan.FromSeconds(60);
    DateTime _lastFront;

    public bool Active { get; private set; }

    /// <param name="front">Oyun şu an önde.</param>
    /// <param name="running">Oturumu başlatan oyun hâlâ çalışıyor.</param>
    public GameChange Update(bool front, bool running, DateTime now)
    {
        if (front)
        {
            _lastFront = now;
            if (Active) return GameChange.None;
            Active = true;
            return GameChange.Started;
        }
        if (!Active || running && now - _lastFront < Away) return GameChange.None;
        Active = false;
        return GameChange.Ended;
    }
}
