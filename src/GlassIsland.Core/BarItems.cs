namespace GlassIsland.Core;

/// <summary>Barlardan çıkarılıp geri eklenebilen bir parça.</summary>
/// <param name="Key">Ayar dosyasındaki adı; değişirse kullanıcının seçimi unutulur.</param>
public sealed record BarItem(string Key, string Glyph, string Name);

/// <summary>Ada, dock ve kenar çubuğunun kişiselleştirilebilen parçaları ve çıkarılanların hangi servisleri durdurduğu.</summary>
public static class BarItems
{
    public const string Level = "island.level", Battery = "island.battery", Bluetooth = "island.bluetooth", Capture = "island.capture";
    public const string Video = "island.video";
    public const string Countdown = "island.countdown";
    public const string Start = "dock.start", Search = "dock.search", Oda = "dock.oda", Tray = "dock.tray", Status = "dock.status", Clock = "dock.clock", Badges = "dock.badges";
    public const string Projects = "side.projects", Files = "side.files", Today = "side.today";

    /// <summary>Adanın sayfaları, <see cref="IslandPage"/> sırasıyla.</summary>
    public static readonly IReadOnlyList<BarItem> Pages =
    [
        new(Key(IslandPage.Media), "\uE8D6", "Müzik"),
        new(Key(IslandPage.Ai), "\uE99A", "Yapay zekâ"),
        new(Key(IslandPage.Controls), "\uE9E9", "Kontrol merkezi"),
        new(Key(IslandPage.Sound), "\uE767", "Ses"),
        new(Key(IslandPage.Shelf), "\uE8B7", "Dosya rafı"),
        new(Key(IslandPage.Clipboard), "\uE77F", "Pano"),
        new(Key(IslandPage.Notes), "\uE70B", "Notlar"),
        new(Key(IslandPage.Calendar), "\uE787", "Takvim"),
        new(Key(IslandPage.World), "\uE909", "Hava ve saatler"),
        new(Key(IslandPage.Timer), "\uE916", "Zamanlayıcı"),
    ];

    /// <summary>Adada kendiliğinden belirip kaybolanlar.</summary>
    public static readonly IReadOnlyList<BarItem> Events =
    [
        new(Level, "\uE706", "Ses ve parlaklık çubuğu"),
        new(Battery, "\uE83F", "Şarj bilgisi"),
        new(Bluetooth, "\uE702", "Bluetooth bağlantısı"),
        new(Capture, "\uE720", "Mikrofon ve kamera noktası"),
        new(Video, "\uE714", "Chrome ve Medya Oynatıcı videosu"),
        new(Countdown, "\uE787", "Ders ve sınav geri sayımı"),
    ];

    public static readonly IReadOnlyList<BarItem> Dock =
    [
        new(Start, "\uE80A", "Başlat düğmesi"),
        new(Search, "\uE721", "Arama"),
        new(Oda, "\uE8BD", "Oda sohbeti"),
        new(Tray, "\uE70E", "Sistem tepsisi"),
        new(Status, "\uE839", "Ağ, ses ve pil"),
        new(Clock, "\uE823", "Saat ve tarih"),
        new(Badges, "\uE99A", "Yapay zekâ rozetleri"),
    ];

    public static readonly IReadOnlyList<BarItem> Side =
    [
        new(Projects, "\uE943", "Projeler"),
        new(Files, "\uE8B7", "Dosyalar"),
        new(Today, "\uE787", "Bugün"),
    ];

    public static string Key(IslandPage page) => "island." + page.ToString().ToLowerInvariant();

    /// <summary>Çıkarılmamış sayfalar, sırasıyla.</summary>
    public static IReadOnlyList<IslandPage> VisiblePages(AppSettings s) =>
        Enum.GetValues<IslandPage>().Where(p => s.Shows(Key(p))).ToArray();

    // Aşağıdakiler bir servisin çalışmasına gerek var mı diye sorar: hiçbir bar kullanmıyorsa servis kapanır.

    public static bool Uses(this AppSettings s, IslandPage page) => s.Island && s.Shows(Key(page));
    public static bool UsesEvent(this AppSettings s, string key) => s.Island && s.Shows(key);
    public static bool UsesDock(this AppSettings s, string key) => s.Dock && s.Shows(key);
    public static bool UsesSide(this AppSettings s) => s.SidePanel && Side.Any(i => s.Shows(i.Key));
    /// <summary>Yapay zekâ oturumlarını izlemek: adanın sayfası ya da dock'taki rozetler için.</summary>
    public static bool UsesAi(this AppSettings s) => s.Uses(IslandPage.Ai) || s.UsesDock(Badges);
    public static bool UsesClipboard(this AppSettings s) => s.ClipboardHistory && s.Uses(IslandPage.Clipboard);
    public static bool UsesCalendar(this AppSettings s) => s.Uses(IslandPage.Calendar) || s.SidePanel && s.Shows(Today);
    public static bool UsesShelf(this AppSettings s) => s.Uses(IslandPage.Shelf) || s.SidePanel && s.Shows(Files);
}
