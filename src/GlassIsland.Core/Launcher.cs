namespace GlassIsland.Core;

public enum LauncherItemKind { App, Window }

/// <summary>Başlatıcıda bir sonuç: Start menüsü uygulaması ya da açık pencere.</summary>
/// <param name="Id">Uygulama için kalıcı kimlik (AUMID ya da kısayol/exe yolu); pencere için "hwnd:1234".</param>
/// <param name="Detail">İkinci satır: pencere için uygulama adı, uygulama için boş ya da yol.</param>
public record LauncherItem(string Id, string Name, LauncherItemKind Kind, string? Detail = null);

/// <summary>Arama ve sıralama (codex uygular).</summary>
public static class LauncherSearch
{
    /// <summary>
    /// Sorguya göre en iyi en fazla <paramref name="max"/> sonuç. Boş sorgu → boş liste.
    /// <paramref name="launchCounts"/>: Id → kaç kez açıldı (sık açılan öne geçer).
    /// </summary>
    public static IReadOnlyList<LauncherItem> Rank(IEnumerable<LauncherItem> items, string query,
                                                   IReadOnlyDictionary<string, int>? launchCounts = null, int max = 8)
        => throw new NotImplementedException();
}
