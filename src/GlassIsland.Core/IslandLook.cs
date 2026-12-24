namespace GlassIsland.Core;

/// <param name="Soft">Simge ve vurgular.</param>
/// <param name="Strong">Üstüne beyaz yazı gelen dolgu.</param>
public sealed record IslandAccent(string Key, string Name, (int R, int G, int B) Soft, (int R, int G, int B) Strong);

/// <param name="Stops">Cam dolgusu renk durakları; boşsa varsayılan koyu cam kullanılır.</param>
/// <param name="Rim">Kenar ışığı rengi.</param>
/// <param name="Clear">Tamamen şeffaf cam.</param>
public sealed record GlassTint(string Key, string Name, (int R, int G, int B)[] Stops, (int R, int G, int B) Rim, bool Clear = false);

/// <summary>Adanın görünüm seçenekleri. Boş anahtar varsayılandır, tanınmayan da ona döner.</summary>
public static class IslandLook
{
    public static IReadOnlyList<IslandAccent> Accents { get; } = new IslandAccent[]
    {
        new("", "Mavi", (0x8F, 0xB8, 0xFF), (0x0A, 0x6C, 0xFF)),
        new("purple", "Mor", (0xC4, 0xA8, 0xFF), (0x7C, 0x4D, 0xE8)),
        new("pink", "Pembe", (0xFF, 0xA3, 0xCB), (0xD0, 0x2E, 0x7E)),
        new("orange", "Turuncu", (0xFF, 0xBC, 0x85), (0xBF, 0x53, 0x0A)),
        new("green", "Yeşil", (0x86, 0xE0, 0xAC), (0x15, 0x7F, 0x3D)),
    };

    public static IReadOnlyList<GlassTint> Glasses { get; } = new GlassTint[]
    {
        new("", "Füme", [], (255, 255, 255)),
        new("sapphire", "Safir", [(34, 76, 176), (16, 40, 116)], (150, 190, 255)),
        new("amethyst", "Ametist", [(92, 54, 170), (52, 28, 116)], (205, 175, 255)),
        new("rose", "Gül", [(154, 42, 98), (100, 22, 68)], (255, 175, 210)),
        new("amber", "Kehribar", [(138, 70, 18), (92, 42, 10)], (255, 205, 140)),
        new("emerald", "Zümrüt", [(12, 96, 70), (8, 62, 50)], (140, 240, 195)),
        new("teal", "Turkuaz", [(12, 92, 114), (8, 56, 82)], (140, 230, 250)),
        new("aurora", "Kutup ışığı", [(34, 76, 184), (88, 50, 170), (130, 36, 116)], (205, 195, 255)),
        new("clear", "Şeffaf", [], (255, 255, 255), Clear: true),
    };

    public static IReadOnlyList<(string Key, string Name, double Scale)> Sizes { get; } =
        new[] { ("small", "Küçük", 0.9), ("", "Normal", 1.0), ("large", "Büyük", 1.15) };

    public static IReadOnlyList<(string Key, string Name, double Radius)> Corners { get; } =
        new[] { ("sharp", "Az yuvarlak", 12.0), ("", "Normal", 24.0), ("round", "Çok yuvarlak", 36.0) };

    public static IslandAccent Accent(string key) => Accents.FirstOrDefault(a => a.Key == key) ?? Accents[0];
    public static GlassTint Glass(string? key) => Glasses.FirstOrDefault(g => g.Key == key) ?? Glasses[0];
    public static double Scale(string key) => Sizes.Where(s => s.Key == key).Select(s => s.Scale).FirstOrDefault(1);
    public static double Radius(string key) => Corners.Where(c => c.Key == key).Select(c => c.Radius).FirstOrDefault(24);
}
