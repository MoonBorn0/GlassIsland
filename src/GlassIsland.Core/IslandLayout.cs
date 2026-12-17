namespace GlassIsland.Core;

public static class IslandLayout
{
    public const double BubbleSize = 40;
    public const double BubbleGap = 8;

    public static bool CoversMonitor(
        (int Left, int Top, int Right, int Bottom) window,
        (int Left, int Top, int Right, int Bottom) monitor) =>
        monitor.Left < monitor.Right && monitor.Top < monitor.Bottom &&
        window.Left <= monitor.Left && window.Top <= monitor.Top &&
        window.Right >= monitor.Right && window.Bottom >= monitor.Bottom;

    public static double BubbleWidthFor(IslandSecondary? secondary) =>
        secondary?.Ai != null || secondary?.Media != null ? BubbleSize : 0;

    public static (double Width, double Height) SizeFor(IslandViewKind kind, bool hovered) => kind switch
    {
        IslandViewKind.Media => hovered ? (340, 120) : (300, 40),
        IslandViewKind.Ai => hovered ? (340, 80) : (300, 40),
        IslandViewKind.Level => (300, 40),
        IslandViewKind.Battery => (220, 40),
        _ => (56, 6),
    };
}
