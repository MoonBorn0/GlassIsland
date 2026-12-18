using System.Text.Json;

namespace GlassIsland.Core;

/// <summary>Halkaların altında ne yazacağı.</summary>
public enum RingDisplay { Percent, Tokens, Cost }

/// <summary>Token / maliyet özetinin kapsadığı dönem (bugün, son 7 gün, son 30 gün).</summary>
public enum UsagePeriod { Today, Week, Month }

public sealed record AppSettings
{
    public bool Acrylic { get; set; } = true;
    public bool LightGlass { get; set; }
    public bool HideNativeOsd { get; set; }
    public bool StartWithWindows { get; set; }
    public RingDisplay RingDisplay { get; set; } = RingDisplay.Percent;
    public UsagePeriod Period { get; set; } = UsagePeriod.Today;
    /// <summary>Sağ kenardaki token çubuğu kapanmadan açık kalsın.</summary>
    public bool SidebarPinned { get; set; }
    /// <summary>Windows görev çubuğunun arka planını GlassIsland camıyla boya.</summary>
    public bool TaskbarTint { get; set; }
    /// <summary>Altta GlassIsland dock'u göster; Windows görev çubuğu otomatik gizlenir.</summary>
    public bool Dock { get; set; }
    /// <summary>Dock açıkken ana ekrandaki Windows görev çubuğunu tamamen gizle.</summary>
    public bool ReplaceTaskbar { get; set; }
    /// <summary>Rahatsız etme: adada yeni olaylar kendiliğinden açılmaz, ses/parlaklık/pil çalışmaya devam eder.</summary>
    public bool DoNotDisturb { get; set; }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GlassIsland", "settings.json");

    public static AppSettings Load(string path)
    {
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path)) ?? new AppSettings();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { }
        return new AppSettings();
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
