using System.Collections.Generic;
using System.Windows.Media;
using GlassIsland.Core;

namespace GlassIsland.App.Launcher;

/// <summary>Başlatıcı penceresinin veri ve eylem tarafı (codex uygular, UI yalnızca bunu kullanır).</summary>
public interface ILauncherBackend
{
    /// <summary>Başlatıcı her açıldığında çağrılır: uygulama listesini (önbellekten) ve açık pencereleri tazeler.</summary>
    void Refresh();

    /// <summary>Sorguya göre sıralı sonuçlar (uygulamalar + açık pencereler). UI iş parçacığında hızlı döner.</summary>
    IReadOnlyList<LauncherItem> Search(string query, int max = 8);

    /// <summary>En sık açılan uygulamalar (geçmiş yoksa birkaç yaygın uygulama), en fazla count.</summary>
    IReadOnlyList<LauncherItem> Pinned(int count);

    /// <summary>Uygulamayı sık kullanılanlardan kaldırır (yeniden açılırsa geri gelebilir).</summary>
    void RemovePinned(LauncherItem item);

    /// <summary>Simge (donmuş, 32 px civarı); bulunamazsa null.</summary>
    ImageSource? Icon(LauncherItem item);

    /// <summary>Uygulamayı açar ya da pencereye geçer; geçmişe yazar.</summary>
    void Activate(LauncherItem item);
}
