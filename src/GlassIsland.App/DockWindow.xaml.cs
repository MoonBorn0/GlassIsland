using System.Windows;
using GlassIsland.App.Dock;
using GlassIsland.Core;

namespace GlassIsland.App;

/// <summary>
/// Altta ortada yüzen dock. İSKELET: arayüz agy tarafından doldurulacak.
/// Görünürlük settings.Dock'a bağlı; ekran alanı ayırma (AppBar) ve Windows çubuğunu gizleme backend tarafında (codex).
/// </summary>
public partial class DockWindow : Window
{
    readonly IDockBackend _backend;
    AppSettings _settings;

    public DockWindow(AppSettings settings, IDockBackend backend)
    {
        _settings = settings;
        _backend = backend;
        InitializeComponent();
    }

    public void ApplySettings(AppSettings settings) => _settings = settings;

    /// <summary>Tam ekran uygulama ön plandayken true: dock tamamen gizlenir.</summary>
    public void SetSuppressed(bool suppressed) { }
}
