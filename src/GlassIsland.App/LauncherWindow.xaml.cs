using System.Windows;
using GlassIsland.App.Launcher;
using GlassIsland.Core;

namespace GlassIsland.App;

/// <summary>
/// Ctrl+Space ile açılan başlatıcı. İSKELET: arayüz agy tarafından doldurulacak.
/// Veri: backend (arama/simge/açma), island.Machine.Current(now) (System, Limits, Usage, Media),
/// island.Artwork, island.RequestPlayPause/Next/Previous.
/// </summary>
public partial class LauncherWindow : Window
{
    readonly IslandWindow _island;
    readonly ILauncherBackend _backend;
    AppSettings _settings;

    public LauncherWindow(IslandWindow island, AppSettings settings, ILauncherBackend backend)
    {
        _island = island;
        _settings = settings;
        _backend = backend;
        InitializeComponent();
    }

    /// <summary>Kısayol: kapalıysa açar ve odaklar, açıksa kapatır.</summary>
    public void Toggle()
    {
        if (IsVisible) Hide();
        else { _backend.Refresh(); Show(); Activate(); }
    }

    public void ApplySettings(AppSettings settings) => _settings = settings;
}
