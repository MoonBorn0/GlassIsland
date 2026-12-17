using System;
using System.Drawing;
using System.Windows.Forms;
using GlassIsland.Core;
using Microsoft.Win32;

namespace GlassIsland.App;

/// <summary>Bildirim alanındaki simge ve ayarlar menüsü.</summary>
internal sealed class TrayIcon : IDisposable
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunName = "GlassIsland";

    readonly NotifyIcon _icon;
    readonly AppSettings _settings;
    readonly Action<AppSettings> _onChanged;

    public TrayIcon(AppSettings settings, Action<AppSettings> onChanged, Action onExit)
    {
        _settings = settings;
        _onChanged = onChanged;

        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripLabel("GlassIsland") { Font = new Font(SystemFonts.MenuFont ?? SystemFonts.DefaultFont, FontStyle.Bold) });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Toggle("Cam efekti (bulanıklık)", () => _settings.Acrylic, v => _settings.Acrylic = v));
        menu.Items.Add(Toggle("Açık renk cam", () => _settings.LightGlass, v => _settings.LightGlass = v));
        menu.Items.Add(Toggle("Windows ses kutusunu gizle", () => _settings.HideNativeOsd, v => _settings.HideNativeOsd = v));
        menu.Items.Add(Toggle("Windows ile başlat", () => _settings.StartWithWindows, v => { _settings.StartWithWindows = v; SetStartup(v); }));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Çıkış", null, (_, _) => onExit());

        _icon = new NotifyIcon
        {
            Icon = LoadIcon(),
            Text = "GlassIsland",
            ContextMenuStrip = menu,
            Visible = true,
        };
        if (_settings.StartWithWindows) SetStartup(true); // exe taşındıysa yolu güncelle
    }

    ToolStripMenuItem Toggle(string text, Func<bool> get, Action<bool> set)
    {
        var item = new ToolStripMenuItem(text) { Checked = get(), CheckOnClick = true };
        item.CheckedChanged += (_, _) =>
        {
            set(item.Checked);
            try { _settings.Save(AppSettings.DefaultPath); }
            catch { /* ayar dosyası yazılamadı: ayar bu oturumda yine de geçerli */ }
            _onChanged(_settings);
        };
        return item;
    }

    static Icon LoadIcon()
    {
        try
        {
            if (Environment.ProcessPath is { } p && Icon.ExtractAssociatedIcon(p) is { } ic) return ic;
        }
        catch { /* varsayılan simgeye düş */ }
        return SystemIcons.Application;
    }

    static void SetStartup(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true) ?? Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled && Environment.ProcessPath is { } path) key.SetValue(RunName, $"\"{path}\"");
            else key.DeleteValue(RunName, throwOnMissingValue: false);
        }
        catch { /* kayıt defterine yazılamadı: sessizce yok say */ }
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
