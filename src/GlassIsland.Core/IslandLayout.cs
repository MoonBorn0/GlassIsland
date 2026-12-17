namespace GlassIsland.Core;

public static class IslandLayout
{
    public const double BubbleSize = 40;
    public const double BubbleGap = 8;
    /// <summary>Boştaki ince çizginin fareyi yakalayan görünmez alanı (çizgiden büyük, üst kenara yapışık).</summary>
    public const double IdleHoverWidth = 120, IdleHoverHeight = 14;

    public static (double Width, double Height) SizeFor(IslandViewKind kind, bool hovered) => kind switch
    {
        IslandViewKind.Media => hovered ? (340, 120) : (300, 40),
        IslandViewKind.Ai => hovered ? (340, 80) : (300, 40),
        IslandViewKind.Level => (300, 40),
        IslandViewKind.Battery => (220, 40),
        // Boşta: üst kenarda ince çizgi; fareyle üstüne gelince limit özeti.
        _ => hovered ? (300, 72) : (36, 6),
    };
}
