namespace GlassIsland.Core;

// Kenar çubuğu: ProjectsTab.
public static partial class Lang
{
    static Dictionary<string, string> SideProjects => new()
    {
        ["Projelerde ara"] = "Search projects",
        ["Yenile"] = "Refresh",
        ["Sonuç bulunamadı"] = "No results",
        ["Yükleniyor…"] = "Loading…",
        ["Bu klasörlerde proje bulunamadı"] = "No projects in these folders",
        ["git yok"] = "no git",
        ["Git durumu okunamadı"] = "Could not read the git status",
        ["{0} değişiklik"] = "{0} changed",
        ["temiz"] = "clean",
        ["Proje klasörü ekle"] = "Add project folder",
        ["Projelerinin içinde durduğu klasörü seç. Alt klasörlerin her biri bir proje olarak listelenir."] = "Choose the folder that holds your projects. Each subfolder is listed as a project.",
        ["Proje klasörleri"] = "Project folders",
        ["Projelere dön"] = "Back to projects",
        ["Klasör"] = "Folder",
        ["Claude'u burada aç"] = "Open Claude here",
        ["Son commitler"] = "Recent commits",
        ["Henüz commit yok"] = "No commits yet",
        ["Çalışma kopyaları"] = "Worktrees",
        ["Açılamadı"] = "Could not open",
        ["az önce"] = "just now",
        ["{0} dk önce"] = "{0} min ago",
        ["{0} sa önce"] = "{0} h ago",
        ["{0} gün önce"] = "{0} d ago",
    };
}
