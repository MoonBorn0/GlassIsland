using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using GlassIsland.App.Services;
using GlassIsland.Core;
using Microsoft.Win32;

namespace GlassIsland.App;

/// <summary>Bildirim alanındaki simge ve kısa menüsü; bütün seçenekler ayarlar penceresinde.</summary>
internal sealed class TrayIcon : IDisposable
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunName = "GlassIsland";

    readonly NotifyIcon _icon;
    readonly AppSettings _settings;
    readonly Action<AppSettings> _onChanged;

    public TrayIcon(AppSettings settings, Action<AppSettings> onChanged, Action onExit, Action toggleLauncher, Action openSettings)
    {
        _settings = settings;
        _onChanged = onChanged;
        _icon = new NotifyIcon
        {
            Icon = LoadIcon(),
            Text = "GlassIsland",
            ContextMenuStrip = BuildMenu(onExit, toggleLauncher, openSettings),
            Visible = true,
        };
        Lang.Changed += () => _icon.ContextMenuStrip = BuildMenu(onExit, toggleLauncher, openSettings);
        if (_settings.StartWithWindows) SetStartup(true); // exe taşındıysa yolu güncelle
    }

    ContextMenuStrip BuildMenu(Action onExit, Action toggleLauncher, Action openSettings)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripLabel("GlassIsland") { Font = new Font(SystemFonts.MenuFont ?? SystemFonts.DefaultFont, FontStyle.Bold) });
        menu.Items.Add(new ToolStripSeparator());
        var update = new ToolStripMenuItem { Visible = false };
        update.Click += (_, _) => { if (UpdateService.Available is { } found) UpdateService.Open(found); };
        menu.Opening += (_, _) =>
        {
            update.Visible = UpdateService.Available != null;
            update.Text = Lang.F("Yeni sürümü indir ({0})", UpdateService.Available?.Version);
        };
        menu.Items.Add(update);
        menu.Items.Add(Lang.T("Başlatıcıyı aç (Ctrl+Space)"), null, (_, _) => toggleLauncher());
        menu.Items.Add(Lang.T("Ayarlar…"), null, (_, _) => openSettings());
        menu.Items.Add(Toggle(Lang.T("Windows görev çubuğunun yerini al"), () => _settings.Dock && _settings.ReplaceTaskbar, v =>
        {
            _settings.ReplaceTaskbar = v;
            if (v) _settings.Dock = true;
        }));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Lang.T("Çıkış"), null, (_, _) => onExit());
        return menu;

        ToolStripMenuItem Toggle(string text, Func<bool> get, Action<bool> set)
        {
            var item = new ToolStripMenuItem(text) { CheckOnClick = true };
            menu.Opening += (_, _) => item.Checked = get();
            item.Click += (_, _) =>
            {
                set(item.Checked);
                _onChanged(_settings);
            };
            return item;
        }
    }

    internal void ShowMenu() => _icon.ContextMenuStrip?.Show(Cursor.Position, ToolStripDropDownDirection.AboveRight);

    static Icon LoadIcon()
    {
        try
        {
            if (Environment.ProcessPath is { } p && Icon.ExtractAssociatedIcon(p) is { } ic) return ic;
        }
        catch { /* varsayılan simgeye düş */ }
        return SystemIcons.Application;
    }

    internal static void SetStartup(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true) ?? Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled && Environment.ProcessPath is { } path) key.SetValue(RunName, $"\"{path}\"");
            else key.DeleteValue(RunName, throwOnMissingValue: false);
        }
        catch { /* kayıt defterine yazılamadı: sessizce yok say */ }
    }

    public void ShowHotkeyConflict() => _icon.ShowBalloonTip(5000, "GlassIsland",
        Lang.T("Ctrl+Space başka bir program tarafından kullanılıyor; başlatıcı kısayolu çalışmıyor."), ToolTipIcon.Warning);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
