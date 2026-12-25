namespace GlassIsland.Core;

/// <summary>Bir Claude Code oturumunun anlık görüntüsü (ana dosya + alt ajan dosyaları birlikte).</summary>
public record ClaudeSession(DateTime LastWriteUtc, bool Pending, long Tokens, string? Folder = null, string? Message = null, AiProgress? Progress = null);

/// <summary>Oturumların son yazılma zamanlarından "çalışıyor / bitti" durumunu çıkarır.</summary>
public sealed class ClaudeActivityTracker
{
    /// <summary>Bu süre içinde yazılan oturum çalışıyor sayılır.</summary>
    public static readonly TimeSpan ActiveWindow = TimeSpan.FromSeconds(15);
    /// <summary>Araç çağrısı sürerken (uzun derleme, test) dosya sessiz kalabilir: daha uzun bekle.</summary>
    public static readonly TimeSpan PendingWindow = TimeSpan.FromMinutes(5);

    public bool IsRunning { get; private set; }

    public AiStatus? Update(IReadOnlyDictionary<string, ClaudeSession> sessions, ClaudeHookTracker hooks,
        DateTime now, bool stopped = false)
    {
        var waiting = hooks.Waiting.ToArray();
        if (waiting.Length > 0)
        {
            IsRunning = true;
            var suffix = waiting.Length > 1 ? Lang.F(" ({0} oturum)", waiting.Length) : "";
            var tokens = waiting.Sum(id => sessions.GetValueOrDefault(id)?.Tokens ?? 0);
            return new AiStatus("Claude", AiState.Waiting, Lang.T("Claude onay bekliyor") + suffix, tokens > 0 ? tokens : null, now);
        }
        // Çok kısa işler iki tarama arasında başlayıp bitebilir.
        if (stopped) IsRunning = true;
        return Update(sessions.Where(s => !hooks.IsStopped(s.Key)).Select(s => s.Value), now);
    }

    /// <summary>Oturum listesi için tek tek durumlar.</summary>
    public static IEnumerable<AiSession> List(IReadOnlyDictionary<string, ClaudeSession> sessions, ClaudeHookTracker hooks, DateTime now)
    {
        var waiting = hooks.Waiting.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, s) in sessions)
        {
            var state = waiting.Contains(id) ? AiState.Waiting
                : !hooks.IsStopped(id) && IsActive(s, now) ? AiState.Running : AiState.Done;
            yield return new("Claude", id, s.Folder, state, s.LastWriteUtc, hooks.MessageOf(id) ?? s.Message, hooks.WindowOf(id) != 0, s.Progress);
        }
    }

    public static bool IsActive(ClaudeSession s, DateTime now) =>
        now - s.LastWriteUtc < ActiveWindow || (s.Pending && now - s.LastWriteUtc < PendingWindow);

    /// <summary>Gösterilecek yeni durumu döndürür; değişiklik yoksa null.</summary>
    public AiStatus? Update(IEnumerable<ClaudeSession> sessions, DateTime now)
    {
        var active = sessions.Where(s => IsActive(s, now)).ToList();
        if (active.Count > 0)
        {
            IsRunning = true;
            var text = active.Count > 1 ? Lang.F("Claude çalışıyor ({0} oturum)", active.Count) : Lang.T("Claude çalışıyor");
            return new AiStatus("Claude", AiState.Running, text, active.Sum(s => s.Tokens), active.Max(s => s.LastWriteUtc));
        }
        if (IsRunning)
        {
            IsRunning = false;
            return new AiStatus("Claude", AiState.Done, Lang.T("Claude bitti"), null, now);
        }
        return null;
    }
}
