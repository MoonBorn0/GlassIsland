namespace GlassIsland.Core;

public static class VideoMirror
{
    /// <summary>Sahnenin yalnızca bir kısmı oynayabilir: hareketi saran en küçük uygun sayfa öğesi videonun gerçek sınırıdır.</summary>
    public static (int Left, int Top, int Right, int Bottom) Snap(
        (int Left, int Top, int Right, int Bottom) motion,
        IEnumerable<(int Left, int Top, int Right, int Bottom)> candidates,
        (int Left, int Top, int Right, int Bottom) page)
    {
        int mw = motion.Right - motion.Left, mh = motion.Bottom - motion.Top;
        long motionArea = (long)mw * mh;
        if (mw <= 0 || mh <= 0) return motion;
        // Sayfanın büyük kısmı zaten oynuyorsa video odur; daha büyük bir sayfa kutusuna genişletme.
        double limit = motionArea * 5 > (long)(page.Right - page.Left) * (page.Bottom - page.Top) ? 1.5 : 6;
        (int Left, int Top, int Right, int Bottom)? best = null;
        long bestArea = long.MaxValue;
        foreach (var candidate in candidates)
        {
            int w = candidate.Right - candidate.Left, h = candidate.Bottom - candidate.Top;
            long area = (long)w * h;
            if (w < 120 || h < 68 || (double)w / h < 0.4 || (double)w / h > 2.7 || area > motionArea * limit) continue;
            int l = Math.Max(candidate.Left, motion.Left), t = Math.Max(candidate.Top, motion.Top);
            int r = Math.Min(candidate.Right, motion.Right), b = Math.Min(candidate.Bottom, motion.Bottom);
            if (r <= l || b <= t || (long)(r - l) * (b - t) < motionArea * 0.95) continue;
            if (area < bestArea) { bestArea = area; best = candidate; }
        }
        return best ?? motion;
    }

    public static bool TitleMatches(string windowTitle, string mediaTitle) =>
        !string.IsNullOrWhiteSpace(mediaTitle) && Normalize(windowTitle).Contains(Normalize(mediaTitle), StringComparison.InvariantCultureIgnoreCase);

    /// <summary>Windows'un Medya Oynatıcı'sı müzik de çalar; yalnızca video oynatırken adaya yansıtılır.</summary>
    public static bool IsPlayerVideo(string? appId, bool isVideo) =>
        isVideo && appId?.StartsWith("Microsoft.ZuneMusic_", StringComparison.OrdinalIgnoreCase) == true;

    static string Normalize(string value) => string.Join(' ', (value ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public static bool IsCovered(int visiblePoints, int totalPoints) => totalPoints > 0 && visiblePoints * 2 < totalPoints;

    public static (int Left, int Top, int Right, int Bottom)? Clip(
        (int Left, int Top, int Right, int Bottom) video,
        (int Left, int Top, int Right, int Bottom) page)
    {
        int width = video.Right - video.Left, height = video.Bottom - video.Top;
        if (width < 120 || height < 68) return null;
        var clip = (Left: Math.Max(video.Left, page.Left), Top: Math.Max(video.Top, page.Top),
            Right: Math.Min(video.Right, page.Right), Bottom: Math.Min(video.Bottom, page.Bottom));
        long inside = Math.Max(0, clip.Right - clip.Left) * (long)Math.Max(0, clip.Bottom - clip.Top);
        if (inside * 2 < (long)width * height || clip.Right <= clip.Left || clip.Bottom <= clip.Top) return null;
        return clip;
    }
}
