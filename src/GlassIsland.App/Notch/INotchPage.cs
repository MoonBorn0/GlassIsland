namespace GlassIsland.App.Notch;

/// <summary>Yalnızca görünürken çalışan (saniye sayan, liste yenileyen) panel sayfası.</summary>
internal interface INotchPage
{
    bool Active { get; set; }
}
