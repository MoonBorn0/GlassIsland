using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GlassIsland.App.Native;
using GlassIsland.Core;

namespace GlassIsland.App;

/// <summary>
/// Uygulamaların sağ tık menüsü (başlatıcı, Başlat paneli): uygulamanın kendi atlama listesi
/// (ör. Chrome → Yeni Gizli pencere, son dosyalar), ardından varsa GlassIsland'ın kendi işlemi.
/// </summary>
internal static class JumpMenu
{
    static readonly SolidColorBrush DefaultFill = Frozen(Color.FromArgb(0xEC, 0x0E, 0x0F, 0x14));

    /// <summary>Sağ tık cam menülerinin dolgu ve kenar ışığını seçili cam rengine göre yeniler.</summary>
    internal static void ApplyTheme(AppSettings settings)
    {
        var res = Application.Current.Resources;
        res["GlassMenuFillBrush"] = GlassPaint.Fill(settings, GlassPaint.PopupAlpha(settings)) ?? DefaultFill;
        res["GlassMenuRimBrush"] = GlassPaint.Rim(settings) ?? res["GlassRimBrush"];
        res["GlassMenuSheenBrush"] = GlassPaint.IsClear(settings) ? Brushes.Transparent : res["GlassSheenBrush"];
        if (GlassPaint.TextShadow(settings) is { } shadow) res["GlassMenuTextShadow"] = shadow;
        else res.Remove("GlassMenuTextShadow");
    }

    static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    internal static ContextMenu Create() => new() { Style = (Style)Application.Current.FindResource("GlassContextMenu") };

    /// <summary>Menüyü doldurur; gösterilecek bir şey yoksa false (menü açılmasın).</summary>
    internal static bool Fill(ContextMenu menu, string? appId, Action? beforeStart, MenuItem? extra = null)
    {
        menu.Items.Clear();
        foreach (var category in JumpList.Read(appId))
        {
            if (menu.Items.Count > 0) menu.Items.Add(new Separator());
            menu.Items.Add(new MenuItem { Header = Text(category.Title ?? "Görevler"), IsEnabled = false });
            foreach (var task in category.Items)
            {
                var entry = new MenuItem { Header = Text(task.Title), ToolTip = task.Title };
                entry.Click += (_, _) =>
                {
                    // Onay penceresi (UAC) ancak pencere öndeyken istenirse öne gelir; önce gizlersek arkada kalır.
                    if (task.RunAsAdmin) { task.Start(); beforeStart?.Invoke(); }
                    else { beforeStart?.Invoke(); task.Start(); }
                };
                menu.Items.Add(entry);
            }
        }
        if (extra != null)
        {
            if (menu.Items.Count > 0) menu.Items.Add(new Separator());
            menu.Items.Add(extra);
        }
        return menu.Items.Count > 0;
    }

    // TextBlock: başlıktaki "_" erişim tuşu sayılmasın, uzun başlıklar kısaltılsın.
    static TextBlock Text(string text) => new() { Text = text, MaxWidth = 320, TextTrimming = TextTrimming.CharacterEllipsis };
}
