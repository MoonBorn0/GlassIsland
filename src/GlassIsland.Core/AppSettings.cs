using System.Text.Json;

namespace GlassIsland.Core;

/// <summary>Token / maliyet özetinin kapsadığı dönem (bugün, son 7 gün, son 30 gün).</summary>
public enum UsagePeriod { Today, Week, Month }

public sealed record AppSettings
{
    public bool Acrylic { get; set; } = true;
    public bool LightGlass { get; set; }
    public bool HideNativeOsd { get; set; }
    public bool StartWithWindows { get; set; }
    /// <summary>Windows görev çubuğunun arka planını GlassIsland camıyla boya.</summary>
    public bool TaskbarTint { get; set; }
    /// <summary>Altta GlassIsland dock'u göster; Windows görev çubuğu otomatik gizlenir.</summary>
    public bool Dock { get; set; }
    /// <summary>Dock eski görünümünde kalsın: alttan biraz yukarıda yüzen yarı saydam cam.</summary>
    public bool FloatingDock { get; set; }
    /// <summary>Dock açıkken ana ekrandaki Windows görev çubuğunu tamamen gizle.</summary>
    public bool ReplaceTaskbar { get; set; }
    /// <summary>Rahatsız etme: adada yeni olaylar kendiliğinden açılmaz, ses/parlaklık/pil çalışmaya devam eder.</summary>
    public bool DoNotDisturb { get; set; }

    /// <summary>Adanın görüneceği ekranın Windows adı (ör. "\\.\DISPLAY2"); boşsa ana ekran.</summary>
    public string IslandScreen { get; set; } = "";

    /// <summary>Günde bir kez GitHub'da yeni sürüm var mı diye bak.</summary>
    public bool CheckUpdates { get; set; } = true;
    /// <summary>Adada haber verilen son yeni sürüm.</summary>
    public string NotifiedVersion { get; set; } = "";

    /// <summary>Arayüz dili: "en" İngilizce, boş Türkçe.</summary>
    public string Language { get; set; } = "";
    /// <summary>Vurgu ve cam rengi, ada boyu ve köşe yuvarlaklığı (bkz. <see cref="IslandLook"/>); boşsa varsayılan.</summary>
    public string Accent { get; set; } = "";
    public string GlassColor { get; set; } = "";
    public string IslandSize { get; set; } = "";
    public string IslandCorners { get; set; } = "";
    /// <summary>Adadaki videonun boyu; 1 varsayılan boy.</summary>
    public double VideoScale { get; set; } = 1;
    /// <summary>Boştaki adada küçük evcil hayvan.</summary>
    public bool Pet { get; set; }
    /// <summary>İndirilenler klasöründeki tarayıcı indirmelerini adada göster.</summary>
    public bool ShowDownloads { get; set; } = true;
    /// <summary>Şarkı ve sanatçı adı lrclib.net'e gönderilir; varsayılan olarak kapalıdır.</summary>
    public bool ShowLyrics { get; set; }

    /// <summary>İşlemci ya da bellek uzun süre doluysa en çok kullanan uygulamayı adada göster.</summary>
    public bool StrainAlerts { get; set; } = true;

    /// <summary>Diğer uygulamaların Windows bildirimlerini adada göster.</summary>
    public bool IslandNotifications { get; set; }
    /// <summary>Windows kutusu kapatılan uygulamalar.</summary>
    public string MutedBanners { get; set; } = "";
    /// <summary>Bildirim sesi kapatılan uygulamalar.</summary>
    public string MutedSounds { get; set; } = "";

    /// <summary>Ana ekranın sol kenarında projeler, dosyalar ve bugün panelini açan kulp.</summary>
    public bool SidePanel { get; set; } = true;

    /// <summary>Ekranın üst ortasındaki ada. Kapalıyken yalnızca not hatırlatmaları için görünür.</summary>
    public bool Island { get; set; } = true;
    /// <summary>Barlardan çıkarılan parçalar (bkz. <see cref="BarItems"/>), virgülle. Yeni eklenen parçalar böylece hep açık başlar.</summary>
    public string Removed { get; set; } = "";

    public bool Shows(string item) => !Removed.Split(',').Contains(item);

    public void Show(string item, bool show)
    {
        var removed = Removed.Split(',', StringSplitOptions.RemoveEmptyEntries).Where(i => i != item);
        Removed = string.Join(',', show ? removed : removed.Append(item));
    }

    /// <summary>Kopyalanan metinleri adanın pano sayfasında tut (yalnızca bellekte).</summary>
    public bool ClipboardHistory { get; set; } = true;
    /// <summary>Başlatıcı dosyaları da bulsun (Windows arama dizini; dışarı bir şey gönderilmez).</summary>
    public bool FileSearch { get; set; } = true;
    /// <summary>Başlatıcıda döviz çevirmek için TCMB'nin günlük kurları indirilsin.</summary>
    public bool Currency { get; set; } = true;
    /// <summary>Ctrl+PrtScn GlassIsland'ın ekran görüntüsü aracını açar.</summary>
    public bool SnipHotkey { get; set; } = true;
    /// <summary>Dokunmatik yüzeyin kenar hareketleriyle ses, parlaklık ve medyayı kontrol et.</summary>
    public bool TouchEdges { get; set; }
    public bool TouchRight { get; set; } = true;
    public bool TouchLeft { get; set; } = true;
    public bool TouchBottom { get; set; } = true;
    public bool TouchCorner { get; set; } = true;

    /// <summary>Kenar hareketleri açıkken bu hareketin kenarı da açık mı?</summary>
    public bool UsesTouch(TouchEdgeAction action) => action switch
    {
        TouchEdgeAction.Volume => TouchRight,
        TouchEdgeAction.Brightness => TouchLeft,
        TouchEdgeAction.Mute => TouchCorner,
        _ => TouchBottom,
    };

    /// <summary>Oyun öndeyken ada gizlenir ve Rahatsız Etmeyin açılır.</summary>
    public bool GameMode { get; set; } = true;
    /// <summary>Rahatsız Etmeyin'i oyun modu açtı; uygulama oyun sırasında kapanırsa sonraki açılışta geri alınır.</summary>
    public bool GameModeDnd { get; set; }

    /// <summary>İzin kancalarının taşıdığı anahtar; web sayfaları ve başka programlar adaya sahte istek gönderemesin.</summary>
    public string HookKey { get; set; } = "";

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
