using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using GlassIsland.App.Services;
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

    public TrayIcon(AppSettings settings, Action<AppSettings> onChanged, Action onExit, Action toggleLauncher)
    {
        _settings = settings;
        _onChanged = onChanged;

        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripLabel("GlassIsland") { Font = new Font(SystemFonts.MenuFont ?? SystemFonts.DefaultFont, FontStyle.Bold) });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Başlatıcıyı aç (Ctrl+Space)", null, (_, _) => toggleLauncher());
        menu.Items.Add(Toggle("Cam efekti (yarı saydam)", () => _settings.Acrylic, v => _settings.Acrylic = v));
        menu.Items.Add(Toggle("Açık renk cam", () => _settings.LightGlass, v => _settings.LightGlass = v));
        menu.Items.Add(Toggle("Token çubuğunu sabitle", () => _settings.SidebarPinned, v => _settings.SidebarPinned = v));
        menu.Items.Add(Toggle("Görev çubuğunu cam yap", () => _settings.TaskbarTint, v => _settings.TaskbarTint = v));
        menu.Items.Add(Toggle("Dock (Windows görev çubuğu otomatik gizlenir)", () => _settings.Dock, v =>
        {
            _settings.Dock = v;
            if (!v) _settings.ReplaceTaskbar = false;
        }));
        menu.Items.Add(Toggle("Windows görev çubuğunun yerini al", () => _settings.Dock && _settings.ReplaceTaskbar, v =>
        {
            _settings.ReplaceTaskbar = v;
            if (v) _settings.Dock = true;
        }));
        menu.Items.Add(Toggle("Windows ses kutusunu gizle", () => _settings.HideNativeOsd, v => _settings.HideNativeOsd = v));
        menu.Items.Add(Toggle("Windows ile başlat", () => _settings.StartWithWindows, v => _settings.StartWithWindows = v));
        menu.Items.Add(new ToolStripSeparator());
        var hooks = new ToolStripMenuItem();
        bool installed = false;
        menu.Opening += (_, _) =>
        {
            try { installed = ClaudeHookInstaller.IsInstalled(ReadSettings(ClaudeSettings)); }
            catch { installed = false; } // Tıklanınca okuma hatasını göster.
            hooks.Text = installed ? "Claude Code kancalarını kaldır" : "Claude Code kancalarını kur";
        };
        hooks.Click += (_, _) => ChangeHooks(installed);
        menu.Items.Add(hooks);
        menu.Items.Add("Çıkış", null, (_, _) => onExit());

        _icon = new NotifyIcon
        {
            Icon = LoadIcon(),
            Text = "GlassIsland",
            ContextMenuStrip = menu,
            Visible = true,
        };
        if (_settings.StartWithWindows) SetStartup(true); // exe taşındıysa yolu güncelle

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

    static string ClaudeSettings => Path.Combine(ClaudeWatcher.ConfigDir, "settings.json");

    static string? ReadSettings(string path)
    {
        try { return File.ReadAllText(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    static void ChangeHooks(bool remove)
    {
        try
        {
            var path = ClaudeSettings;
            var original = ReadSettings(path);
            bool keptForeignStatusLine = false;
            var updated = remove ? ClaudeHookInstaller.Uninstall(original) : ClaudeHookInstaller.Install(original, out keptForeignStatusLine);
            Directory.CreateDirectory(ClaudeWatcher.ConfigDir);
            var backup = path + ".glassisland.bak";
            if (original != null && !File.Exists(backup)) File.Copy(path, backup);
            var temp = path + "." + Guid.NewGuid() + ".tmp";
            try
            {
                File.WriteAllText(temp, updated);
                if (ReadSettings(path) != original) throw new IOException("Ayarlar değişti. Tekrar deneyin.");
                File.Move(temp, path, overwrite: original != null);
            }
            finally { File.Delete(temp); }
            var message = remove ? "Claude Code kancaları kaldırıldı." : "Claude Code kancaları kuruldu.";
            if (keptForeignStatusLine)
                message += "\nClaude limitlerini göstermek için GlassIsland durum satırı gerekir. Mevcut durum satırınız değiştirilmedi.";
            MessageBox.Show(message, "GlassIsland");
        }
        catch (Exception e)
        {
            MessageBox.Show("Claude ayarları güncellenemedi.\n" + e.Message, "GlassIsland", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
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
        "Ctrl+Space başka bir program tarafından kullanılıyor; başlatıcı kısayolu çalışmıyor.", ToolTipIcon.Warning);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
