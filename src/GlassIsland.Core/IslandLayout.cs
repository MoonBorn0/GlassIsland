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
    /// <summary>Claude'un sorusu: dört seçenek açıklamalarıyla sığsın diye daha uzun.</summary>
    public const double QuestionHeight = 340;
    /// <summary>Bildirim kartının kapalı ve en fazla açılacağı boyu.</summary>
    public const double NoticeWidth = 400, NoticeHeight = 56, MaxNoticeHeight = 320;
    /// <summary>Kapalı görünümde ikinci etkinliğin (müzik ya da başka bir yapay zeka) sağda kapladığı yer.</summary>
    public const double SecondaryWidth = 34;
    /// <summary>Şarkı sözü görünümü: kapalı adanın genişliği ve müzik sayfasındaki alt şerit.</summary>
    public const double LyricsWidth = 400, LyricsHeight = 44;

    const double MinVideoScale = 0.6, MaxVideoScale = 2;
    /// <summary>Video görünürken pencerenin boyu: en büyük video, kulaklar ve gölge payı sığar.</summary>
    public static readonly (double Width, double Height) VideoWindow = (780, 456);

    /// <summary>Tekerleğin bir tıkı (120) videoyu %10 büyütür ya da küçültür.</summary>
    public static double StepVideoScale(double scale, double delta) =>
        double.IsFinite(scale) ? Math.Clamp(scale + delta / 1200, MinVideoScale, MaxVideoScale) : 1;

    public static (double Width, double Height) VideoSize(double aspect, double scale = 1)
    {
        if (aspect <= 0 || double.IsNaN(aspect) || double.IsInfinity(aspect)) aspect = 16.0 / 9;
        double height = Math.Min(203, 360 / aspect) * StepVideoScale(scale, 0);
        return (height * aspect, height);
    }

    /// <summary>Fare üstündeyken panel açılır; limit uyarısı, hatırlatma, bildirim, yeni sürüm ve izin isteği kapatılana kadar kendi görünümünde kalır.</summary>
    public static bool IsPanelOpen(IslandViewKind kind, bool hovered) => hovered && kind is not (IslandViewKind.Video or IslandViewKind.LimitAlert or IslandViewKind.Reminder or IslandViewKind.Notice or IslandViewKind.Update or IslandViewKind.Permission);

    /// <summary>Çentiğin boyu. Tam ekran bir uygulama öndeyken boştaki çentik ince bir çizgiye iner (film ve oyunu kapatmasın).</summary>
    public static (double Width, double Height) SizeFor(IslandView view, bool hovered, bool fullscreen, bool pet = false, double noticeHeight = NoticeHeight, bool panelLyrics = false, double videoScale = 1)
    {
        if (IsPanelOpen(view.Kind, hovered)) return (PanelWidth, PanelHeight + (panelLyrics ? LyricsHeight : 0));
        if (view.Kind == IslandViewKind.Video)
        {
            var (pictureWidth, pictureHeight) = VideoSize(view.Video?.Aspect ?? 16.0 / 9, videoScale);
            return (Math.Max(pictureWidth, 200) + 20, 8 + pictureHeight + 30);
        }
        double extra = view.Secondary != null ? SecondaryWidth : 0;
        return view.Kind switch
        {
            IslandViewKind.Media => ((view.Lyrics ? LyricsWidth : 300) + extra + (view.Mark != AiMark.None && view.Secondary == null ? 12 : 0) + (pet ? 32 : 0), 40),
            IslandViewKind.Ai => (300 + extra, 40),
            IslandViewKind.Level => (300, 40),
            IslandViewKind.Battery => (220, 40),
            IslandViewKind.LimitAlert => (340, 40),
            IslandViewKind.Reminder => (NoticeWidth, NoticeHeight),
            IslandViewKind.Notice => (NoticeWidth, hovered && !double.IsNaN(noticeHeight) && !double.IsInfinity(noticeHeight)
                ? Math.Clamp(noticeHeight, NoticeHeight, MaxNoticeHeight) : NoticeHeight),
            IslandViewKind.Permission => (PanelWidth, view.Permission?.Request.Questions != null ? QuestionHeight : PanelHeight),
            IslandViewKind.Timer or IslandViewKind.Device or IslandViewKind.Update or IslandViewKind.Download => (300, 40),
            _ => fullscreen ? (56, 6) : (Math.Min(PanelWidth, 150
                + (view.Media is { IsPlaying: true } ? 30 : 0)
                + (view.TimerText != null ? 58 : 0)
                + (view.Countdown != null ? 148 : 0)
                + (view.Capture != null ? 26 : 0)
                + (view.Download != null ? 80 : 0)
                + (pet ? 30 : 0)
                + (view.Work != null ? (view.TimerText == null && view.Countdown == null && view.Download == null ? 190 : 34) : 0)
                + (view.Mark != AiMark.None ? 12 : 0)), 32),
        };
    }

    /// <summary>İçeri çekilmiş görünüm: söz hazırsa ve müzik çalıyorsa şarkı sözleri kalır, yoksa pil ve saat görünür.</summary>
    public static IslandView Tuck(IslandView view, MediaInfo? media, bool lyrics) =>
        lyrics && media is { IsPlaying: true }
            ? view with
            {
                Kind = IslandViewKind.Media,
                Media = media,
                Lyrics = true,
                Secondary = view.Ai is { State: AiState.Running } a
                    ? new IslandSecondary(Ai: a)
                    : (view.Secondary?.Ai != null ? view.Secondary : null),
            }
            : view with { Kind = IslandViewKind.Idle, Secondary = null, Media = media, Lyrics = false };

    /// <summary>Seçilen ekran; takılı değilse ana ekran.</summary>
    public static T PickScreen<T>(IReadOnlyList<T> screens, Func<T, string> name, Func<T, bool> isPrimary, string wanted) where T : class =>
        screens.FirstOrDefault(s => string.Equals(name(s), wanted, StringComparison.OrdinalIgnoreCase))
        ?? screens.FirstOrDefault(isPrimary) ?? screens[0];

    /// <summary>Pencerenin ekranın üst ortasındaki yeri, cihaz pikseli.</summary>
    public static (int Left, int Top, int Width, int Height) WindowBounds(
        (int Left, int Top, int Width, int Height) screen, double width, double height, double scale)
    {
        int w = (int)Math.Round(width * scale), h = (int)Math.Round(height * scale);
        return (screen.Left + (screen.Width - w) / 2, screen.Top, w, h);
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

    /// <summary>Panel açılırken hangi sayfa gelsin: müzik ya da süre görünümündeyse onunki, yoksa yapay zekâ (token) sayfası.</summary>
    /// <param name="pages">Kullanıcının çıkarmadığı sayfalar; boş olamaz.</param>
    public static IslandPage PageFor(IslandViewKind kind, IslandPage last, IReadOnlyList<IslandPage> pages)
    {
        var page = kind switch
        {
            IslandViewKind.Media or IslandViewKind.Video => IslandPage.Media,
            IslandViewKind.Timer => IslandPage.Timer,
            _ => IslandPage.Ai,
        };
        return pages.Contains(page) ? page : pages.Contains(last) ? last : pages[0];
    }

    /// <summary>Altta her zaman görünen simge sayısı: ilk üç sayfa, kalanlar okla açılır. Dört sayfada ok yerine dördüncü simge durur.</summary>
    public static int MainPages(int pages) => pages <= 4 ? pages : 3;

    /// <summary>Tekerlekle gidilecek sayfa. Simgeler kapalıyken yalnızca her zaman görünen sayfalar arasında gezilir.</summary>
    public static IslandPage StepPage(IslandPage page, int step, bool expanded, IReadOnlyList<IslandPage> pages)
    {
        int index = Enumerable.Range(0, pages.Count).FirstOrDefault(i => pages[i] == page);
        return pages[Math.Clamp(index + step, 0, (expanded ? pages.Count : MainPages(pages.Count)) - 1)];
    }
}

public enum IslandPage { Media, Ai, Controls, Sound, Shelf, Clipboard, Notes, Calendar, World, Timer }
