using System;
using System.Windows;
using GlassIsland.Core;

namespace GlassIsland.App;

/// <summary>
/// Sağ kenardaki token çubuğu. Veriyi adayla aynı durum makinesinden okur (Current(now).Limits / Usage / System).
/// İSKELET: içerik agy tarafından doldurulacak.
/// </summary>
public partial class SidebarWindow : Window
{
    readonly IslandStateMachine _machine;
    AppSettings _settings;

    /// <summary>Kullanıcı çubuktaki ayarları değiştirdi; App kaydeder, adaya ve tepsiye de uygular.</summary>
    public event Action<AppSettings>? SettingsChanged;

    public SidebarWindow(IslandStateMachine machine, AppSettings settings)
    {
        _machine = machine;
        _settings = settings;
        InitializeComponent();
    }

    public void ApplySettings(AppSettings settings) => _settings = settings;

    /// <summary>Tam ekran uygulama ön plandayken true: çubuk tamamen gizlenir (iğneli olsa bile).</summary>
    public void SetSuppressed(bool suppressed) { }

    void RaiseSettingsChanged(AppSettings s) => SettingsChanged?.Invoke(s);
}
