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

    /// <summary>Önce sabitlenmişler (Windows görev çubuğundaki sırayla), sonra sabitlenmemiş çalışanlar.</summary>
    IReadOnlyList<DockItem> Items();

    /// <summary>Simge (donmuş, ~32 px, önbellekli); yoksa null.</summary>
    ImageSource? Icon(DockItem item);

    /// <summary>Çalışmıyorsa aç; ön plandaysa küçült; değilse öne getir (birden çok pencerede sıradakine geç).</summary>
    void Click(DockItem item);

    /// <summary>Yeni pencere / yeni örnek aç (orta tık, sağ tık menüsü).</summary>
    void Launch(DockItem item);

    /// <summary>Uygulamanın tüm pencerelerini kapat (sağ tık menüsü).</summary>
    void Close(DockItem item);

    void OpenStart();
    void OpenSearch();
    /// <summary>Windows'un gizli simgeler (tepsi) taşma alanını aç.</summary>
    void OpenTray();
    /// <summary>Hızlı ayarlar (Wi-Fi, ses, …), Win+A.</summary>
    void OpenQuickSettings();
    /// <summary>Bildirimler ve takvim, Win+N.</summary>
    void OpenNotifications();

    DockStatus Status();
}
