namespace GlassIsland.Core;

public static class IslandLayout
{
    public const double BubbleSize = 40;
    public const double BubbleGap = 8;
    /// <summary>Boştaki ince çizginin fareyi yakalayan görünmez alanı (çizgiden büyük, üst kenara yapışık).</summary>
    public const double IdleHoverWidth = 120, IdleHoverHeight = 14;
    /// <summary>Ada içi ayarlar paneli boyutu.</summary>
    public const double SettingsWidth = 340, SettingsHeight = 200;
    /// <summary>Halka üstüne gelince açılan detay kartının hedef boyutu ve boşluğu.</summary>
    public const double CardWidth = 220, CardHeight = 92, CardRadius = 16, CardGap = 8;

    public static (double Width, double Height) SizeFor(IslandViewKind kind, bool hovered) => kind switch
    {
        IslandViewKind.Media => hovered ? (340, 120) : (300, 40),
        IslandViewKind.Ai => hovered ? (340, 80) : (300, 40),
        IslandViewKind.Level => (300, 40),
        IslandViewKind.Battery => (220, 40),
        // Boşta: üst kenarda ince çizgi; fareyle üstüne gelince limit özeti + CPU/RAM çubukları.
        _ => hovered ? (340, 100) : (36, 6),
    };
}
