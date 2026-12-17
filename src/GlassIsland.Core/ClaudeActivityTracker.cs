namespace GlassIsland.Core;

/// <summary>Claude Code kayıt dosyasının son yazılma zamanından "çalışıyor / bitti" durumunu çıkarır.</summary>
public sealed class ClaudeActivityTracker
{
    public static readonly TimeSpan ActiveWindow = TimeSpan.FromSeconds(15);

    public bool IsRunning { get; private set; }

    /// <summary>Gösterilecek yeni durumu döndürür; değişiklik yoksa null.</summary>
    public AiStatus? Update(DateTime? lastWriteUtc, long tokens, DateTime now)
    {
        if (lastWriteUtc is { } w && now - w < ActiveWindow)
        {
            IsRunning = true;
            return new AiStatus("Claude", AiState.Running, "Claude çalışıyor", tokens, w);
        }
        if (IsRunning)
        {
            IsRunning = false;
            return new AiStatus("Claude", AiState.Done, "Claude bitti", tokens, now);
        }
        return null;
    }
}
