namespace GlassIsland.Core;

public static class IslandLayout
{
    public static bool CoversMonitor(
        (int Left, int Top, int Right, int Bottom) window,
        (int Left, int Top, int Right, int Bottom) monitor) =>
        monitor.Left < monitor.Right && monitor.Top < monitor.Bottom &&
        window.Left <= monitor.Left && window.Top <= monitor.Top &&
        window.Right >= monitor.Right && window.Bottom >= monitor.Bottom;

    /// <summary>Üstüne gelince açılan sayfalı panel.</summary>
    public const double PanelWidth = 460, PanelHeight = 196;
    /// <summary>Kapalı görünümde ikinci etkinliğin (müzik ya da başka bir yapay zeka) sağda kapladığı yer.</summary>
    public const double SecondaryWidth = 34;

    /// <summary>Fare üstündeyken panel açılır; limit uyarısı ve izin isteği kapatılana kadar kendi görünümünde kalır.</summary>
    public static bool IsPanelOpen(IslandViewKind kind, bool hovered) => hovered && kind is not (IslandViewKind.LimitAlert or IslandViewKind.Permission);

    /// <summary>Çentiğin boyu. Tam ekran bir uygulama öndeyken boştaki çentik ince bir çizgiye iner (film ve oyunu kapatmasın).</summary>
    public static (double Width, double Height) SizeFor(IslandView view, bool hovered, bool fullscreen)
    {
        if (IsPanelOpen(view.Kind, hovered)) return (PanelWidth, PanelHeight);
        double extra = view.Secondary != null ? SecondaryWidth : 0;
        return view.Kind switch
        {
            IslandViewKind.Media or IslandViewKind.Ai => (300 + extra, 40),
            IslandViewKind.Level => (300, 40),
            IslandViewKind.Battery => (220, 40),
            IslandViewKind.LimitAlert => (340, 40),
            IslandViewKind.Permission => (PanelWidth, PanelHeight),
            IslandViewKind.Timer or IslandViewKind.Device => (300, 40),
            _ => fullscreen ? (56, 6) : (150 + (view.TimerText != null ? 58 : 0) + (view.Capture != null ? 26 : 0), 32),
        };
    }

    /// <summary>
    /// İçerik alanının sol kenarı ve genişliği: orta noktadan iki yana aynı sayıda tam cihaz pikseli.
    /// Kesirli genişlikte kenarlar ayrı ayrı yuvarlanıyor, ortalanan içerik animasyon boyunca 1 px sağa sola titriyordu.
    /// </summary>
    public static (double Left, double Width) CenteredSpan(double center, double width, double scale)
    {
        double middle = Math.Floor(center * scale), half = Math.Round(width * scale / 2);
        return ((middle - half) / scale, 2 * half / scale);
    }

    /// <summary>Panel açılırken hangi sayfa gelsin: çalan müzik ya da yapay zeka varsa onunki, yoksa son bakılan.</summary>
    public static IslandPage PageFor(IslandViewKind kind, IslandPage last) => kind switch
    {
        IslandViewKind.Media => IslandPage.Media,
        IslandViewKind.Ai => IslandPage.Ai,
        IslandViewKind.Timer => IslandPage.Timer,
        _ => last,
    };
}

public enum IslandPage { Media, Controls, Ai, Shelf, Clipboard, Timer }
