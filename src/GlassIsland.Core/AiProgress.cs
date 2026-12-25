namespace GlassIsland.Core;

public enum AiStepState { Pending, Active, Done }

/// <summary>Yapay zekânın görev listesindeki bir adım.</summary>
public sealed record AiStep(string Text, AiStepState State);

/// <summary>Görev listesi yoksa gösterilen kısa durum: son kullanılan araçtan çıkar.</summary>
public enum AiActivity { None, Reading, Editing, Command }

/// <summary>Bir oturumun şu anki işi: adımları, son yaptığı şey ve işin başladığı an (UTC).</summary>
public sealed record AiProgress(IReadOnlyList<AiStep> Steps, AiActivity Activity = AiActivity.None, DateTime? StartedAt = null)
{
    /// <summary>Süren adımın sırası (1'den başlar); süren yoksa biten adım sayısı.</summary>
    public int Position
    {
        get
        {
            for (int i = 0; i < Steps.Count; i++) if (Steps[i].State == AiStepState.Active) return i + 1;
            return Steps.Count(s => s.State == AiStepState.Done);
        }
    }

    /// <summary>"2/4"; adım yoksa null.</summary>
    public string? Count => Steps.Count == 0 ? null : $"{Position}/{Steps.Count}";

    /// <summary>Süren adımın metni; yoksa kısa durum.</summary>
    public string CurrentText => Steps.FirstOrDefault(s => s.State == AiStepState.Active)?.Text ?? Lang.T(Activity switch
    {
        AiActivity.Reading => "Okuyor",
        AiActivity.Editing => "Düzenliyor",
        AiActivity.Command => "Komut çalıştırıyor",
        _ => "Çalışıyor",
    });
}

/// <summary>Biten işin kapalı adadaki noktası: bakılana kadar mavi, bakılınca yeşile dönüp söner.</summary>
public enum AiMark { None, Unseen, Seen }
