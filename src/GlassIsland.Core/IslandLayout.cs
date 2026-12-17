namespace GlassIsland.Core;

public static class IslandLayout
{
    public const double BubbleSize = 40;
    public const double BubbleGap = 8;
    /// <summary>Kalan limit baloncuğundaki mini halkaların boyutu, aralığı, yan boşluğu ve üst sınırı.</summary>
    public const double LimitBubbleRingSize = 26, LimitBubbleRingGap = 4, LimitBubblePadding = 8;
    public const int MaxLimitBubbleCount = 3;
    /// <summary>Boştaki ince çizginin fareyi yakalayan görünmez alanı (çizgiden büyük, üst kenara yapışık).</summary>
    public const double IdleHoverWidth = 120, IdleHoverHeight = 14;
    /// <summary>Ada içi ayarlar paneli boyutu.</summary>
    public const double SettingsWidth = 340, SettingsHeight = 200;
    /// <summary>Halka üstüne gelince açılan detay kartının hedef boyutu ve boşluğu.</summary>
    public const double CardWidth = 220, CardHeight = 92, CardRadius = 16, CardGap = 8;

    /// <summary>Kalan limit baloncuğunun hedef genişliği: 1 kaynakta 40 px daire, 2-3 kaynakta kapsül (72 / 102 px).</summary>
    public static double LimitsBubbleWidth(int count)
    {
        if (count <= 0) return 0;
        if (count == 1) return BubbleSize;
        int n = Math.Min(count, MaxLimitBubbleCount);
        return LimitBubblePadding * 2 + n * LimitBubbleRingSize + (n - 1) * LimitBubbleRingGap;
    }

    /// <summary>İkinci etkinlik baloncuğunun hedef genişliği (yoksa 0).</summary>
    public static double BubbleWidthFor(IslandSecondary? secondary)
    {
        if (secondary == null) return 0;
        if (secondary.Ai != null || secondary.Media != null) return BubbleSize;
        if (secondary.Limits is { Count: > 0 } limits)
        {
            int count = 0;
            for (int i = 0; i < limits.Count && count < MaxLimitBubbleCount; i++)
                if (limits[i].Primary != null) count++;
            return LimitsBubbleWidth(count);
        }
        return 0;
    }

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
