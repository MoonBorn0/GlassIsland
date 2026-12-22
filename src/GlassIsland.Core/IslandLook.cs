namespace GlassIsland.Core;

/// <param name="Soft">Simge ve vurgular.</param>
/// <param name="Strong">Üstüne beyaz yazı gelen dolgu.</param>
public sealed record IslandAccent(string Key, string Name, (int R, int G, int B) Soft, (int R, int G, int B) Strong);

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

    public static IReadOnlyList<(string Key, string Name, double Scale)> Sizes { get; } =
        new[] { ("small", "Küçük", 0.9), ("", "Normal", 1.0), ("large", "Büyük", 1.15) };

    public static IReadOnlyList<(string Key, string Name, double Radius)> Corners { get; } =
        new[] { ("sharp", "Az yuvarlak", 12.0), ("", "Normal", 24.0), ("round", "Çok yuvarlak", 36.0) };

    public static IslandAccent Accent(string key) => Accents.FirstOrDefault(a => a.Key == key) ?? Accents[0];
    public static double Scale(string key) => Sizes.Where(s => s.Key == key).Select(s => s.Scale).FirstOrDefault(1);
    public static double Radius(string key) => Corners.Where(c => c.Key == key).Select(c => c.Radius).FirstOrDefault(24);
}
