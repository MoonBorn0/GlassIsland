using System.Globalization;
using System.Text;

namespace GlassIsland.Core;

public enum LauncherItemKind { App, Window, Workspace, Command, File, Answer }

/// <summary>Başlatıcıda bir sonuç: uygulama, açık pencere, çalışma düzeni, GlassIsland komutu, dosya ya da hesap sonucu.</summary>
/// <param name="Id">Uygulama için kalıcı kimlik (AUMID ya da kısayol/exe yolu); pencere için "hwnd:1234", dosya için yol,
/// düzen için ad, hesap sonucu için panoya kopyalanacak metin.</param>
/// <param name="Detail">İkinci satır: pencere için uygulama adı, dosya için klasör, uygulama için boş ya da yol.</param>
public record LauncherItem(string Id, string Name, LauncherItemKind Kind, string? Detail = null);

/// <summary>Türkçe karakterlere duyarsız arama ve sıralama.</summary>
public static class LauncherSearch
{
    /// <summary>
    /// Sorguya göre en iyi en fazla <paramref name="max"/> sonuç. Boş sorgu → boş liste.
    /// <paramref name="launchCounts"/>: Id → kaç kez açıldı (sık açılan öne geçer).
    /// </summary>
    public static IReadOnlyList<LauncherItem> Rank(IEnumerable<LauncherItem> items, string query,
                                                   IReadOnlyDictionary<string, int>? launchCounts = null, int max = 8)
    {
        if (max <= 0 || string.IsNullOrWhiteSpace(query)) return [];
        var needle = Fold(query.Trim());
        if (needle.Length == 0) return [];
        return items.Select(item => (item, score: Match(Fold(item.Name), needle)))
            .Where(hit => hit.score > 0)
            .OrderByDescending(hit => hit.score)
            .ThenByDescending(hit => launchCounts?.GetValueOrDefault(hit.item.Id) ?? 0)
            // Eşitlikte GlassIsland'ın kendi işleri önde: hiç açılmamış uygulamaların arkasında kaybolmasın.
            .ThenBy(hit => hit.item.Kind is LauncherItemKind.Workspace or LauncherItemKind.Command ? 0 : 1)
            .ThenBy(hit => hit.item.Kind)
            .ThenBy(hit => hit.item.Name.Length)
            .Take(max)
            .Select(hit => hit.item).ToArray();
    }

    /// <summary>
    /// Sonradan gelen sonuçları listeye ekler: hesap sonucu en üste, dosyalar en alta. Dosya varsa öbürlerinden
    /// en az dördü kalır, gerisi yer açar.
    /// </summary>
    public static IReadOnlyList<LauncherItem> Combine(IReadOnlyList<LauncherItem> main, IReadOnlyList<LauncherItem> late, int max)
    {
        var top = late.Where(i => i.Kind == LauncherItemKind.Answer).Concat(main).ToArray();
        var files = late.Where(i => i.Kind != LauncherItemKind.Answer).ToArray();
        int keep = Math.Min(top.Length, Math.Max(Math.Min(4, max), max - files.Length));
        return top.Take(keep).Concat(files.Take(max - keep)).ToArray();
    }

    /// <summary>0 (eşleşmiyor) ile 6 (aynı) arası.</summary>
    public static int Score(string name, string query) => Match(Fold(name), Fold(query.Trim()));

    internal static string Fold(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (char c in text.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                result.Append(c == 'ı' ? 'I' : char.ToUpperInvariant(c));
        return result.ToString();
    }

    static int Match(string name, string query)
    {
        if (name == query) return 6;
        if (name.StartsWith(query, StringComparison.Ordinal)) return 5;
        int initials = 0, matched = 0;
        for (int i = 0; i < name.Length; i++)
        {
            if (char.IsLetterOrDigit(name[i]) && (i == 0 || !char.IsLetterOrDigit(name[i - 1])))
            {
                if (name.AsSpan(i).StartsWith(query, StringComparison.Ordinal)) return 4;
                if (initials >= 0 && initials < query.Length)
                    initials = name[i] == query[initials] ? initials + 1 : -1;
            }
            if (matched < query.Length && name[i] == query[matched]) matched++;
        }
        if (initials == query.Length) return 3;
        if (name.Contains(query, StringComparison.Ordinal)) return 2;
        return matched == query.Length ? 1 : 0;
    }
}
