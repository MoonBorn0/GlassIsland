using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace GlassIsland.App.Dock;

/// <summary>Dock'ta bir uygulama: sabitlenmiş ve/veya çalışan (pencereleri uygulamaya göre gruplanır).</summary>
/// <param name="Id">Kalıcı kimlik: exe yolu (küçük harf) ya da Store uygulaması için AUMID.</param>
/// <param name="Active">Pencerelerinden biri ön planda.</param>
public record DockItem(string Id, string Name, bool Pinned, bool Running, bool Active, int WindowCount);

/// <summary>Sağ taraftaki durum: ses, ağ, pil.</summary>
public record DockStatus(int VolumePercent, bool Muted, bool NetworkUp, bool Wifi, int? BatteryPercent, bool Charging);

/// <summary>Dock'un veri ve eylem tarafı (codex uygular; UI yalnızca bunu kullanır). Tüm üyeler UI iş parçacığından çağrılır.</summary>
public interface IDockBackend
{
    /// <summary>Pencere açıldı/kapandı/öne geldi ya da sabitler değişti; UI Items()'ı yeniden okur.</summary>
    event Action? Changed;

    /// <summary>Önce GlassIsland sabitleri, sonra sabitlenmemiş çalışanlar.</summary>
    IReadOnlyList<DockItem> Items(nint monitor);
    IReadOnlyList<nint> Windows(DockItem item, nint monitor);

    /// <summary>Simge (donmuş, ~32 px, önbellekli); yoksa null.</summary>
    ImageSource? Icon(DockItem item);

    /// <summary>Çalışmıyorsa aç; ön plandaysa küçült; değilse öne getir (birden çok pencerede sıradakine geç).</summary>
    void Click(DockItem item, nint monitor);
    bool MovePin(DockItem item, int index);

    /// <summary>Yeni pencere / yeni örnek aç (orta tık, sağ tık menüsü).</summary>
    void Launch(DockItem item);

    /// <summary>Uygulamanın atlama listesi (görevler, özel kategoriler); arka planda okunur.</summary>
    System.Threading.Tasks.Task<IReadOnlyList<Native.JumpCategory>> JumpList(DockItem item);

    bool CanTogglePin(DockItem item);
    bool TogglePin(DockItem item);

    /// <summary>Uygulamanın tüm pencerelerini kapat (sağ tık menüsü).</summary>
    void Close(DockItem item);

    DockStatus Status();
}
