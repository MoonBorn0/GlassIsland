namespace GlassIsland.Core;

/// <summary>Bir Claude Code oturumunun anlık görüntüsü (ana dosya + alt ajan dosyaları birlikte).</summary>
public record ClaudeSession(DateTime LastWriteUtc, bool Pending, long Tokens);

/// <summary>Oturumların son yazılma zamanlarından "çalışıyor / bitti" durumunu çıkarır.</summary>
public sealed class ClaudeActivityTracker
{
    /// <summary>Bu süre içinde yazılan oturum çalışıyor sayılır.</summary>
    public static readonly TimeSpan ActiveWindow = TimeSpan.FromSeconds(15);
    /// <summary>Araç çağrısı sürerken (uzun derleme, test) dosya sessiz kalabilir: daha uzun bekle.</summary>
    public static readonly TimeSpan PendingWindow = TimeSpan.FromMinutes(5);

    public bool IsRunning { get; private set; }

    public static bool IsActive(ClaudeSession s, DateTime now) =>
        now - s.LastWriteUtc < ActiveWindow || (s.Pending && now - s.LastWriteUtc < PendingWindow);

    /// <summary>Gösterilecek yeni durumu döndürür; değişiklik yoksa null.</summary>
    public AiStatus? Update(IEnumerable<ClaudeSession> sessions, DateTime now)
    {
        var active = sessions.Where(s => IsActive(s, now)).ToList();
        if (active.Count > 0)
        {
            IsRunning = true;
            var text = active.Count > 1 ? $"Claude çalışıyor ({active.Count} oturum)" : "Claude çalışıyor";
            return new AiStatus("Claude", AiState.Running, text, active.Sum(s => s.Tokens), active.Max(s => s.LastWriteUtc));
        }
        if (IsRunning)
        {
            IsRunning = false;
            return new AiStatus("Claude", AiState.Done, "Claude bitti", null, now);
        }
        return null;
    }
}
