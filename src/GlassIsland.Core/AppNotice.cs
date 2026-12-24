namespace GlassIsland.Core;

/// <summary>Başka bir uygulamanın Windows bildirimi ya da "bilgisayarı ne yoruyor" uyarısı.</summary>
/// <param name="AppId">Uygulamayı açmak için AppUserModelID.</param>
public sealed record AppNotice(string App, string Body, string? AppId, bool OpensTaskManager = false)
{
    /// <summary>Kapalı tek satır görünümü: satır sonlarını ayırıcıyla birleştirir.</summary>
    public string SingleLine => string.Join(" · ",
        Body.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}

/// <summary>Bildirim merkezinin art arda okunan listelerinden yeni gelenleri ayırır; ilk okumadakiler eski sayılır.</summary>
public sealed class NoticeTracker
{
    HashSet<uint>? _seen;

    public void Reset() => _seen = null;

    public IReadOnlyList<uint> New(IReadOnlyCollection<uint> ids)
    {
        var fresh = _seen == null ? new List<uint>() : ids.Where(id => !_seen.Contains(id)).ToList();
        _seen = ids.ToHashSet();
        return fresh;
    }
}
