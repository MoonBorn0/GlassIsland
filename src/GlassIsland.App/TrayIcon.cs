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
        var update = new ToolStripMenuItem { Visible = false };
        update.Click += (_, _) => { if (UpdateService.Available is { } found) UpdateService.Open(found); };
        menu.Opening += (_, _) =>
        {
            update.Visible = UpdateService.Available != null;
            update.Text = $"Yeni sürümü indir ({UpdateService.Available?.Version})";
        };
        menu.Items.Add(update);
        menu.Items.Add("Başlatıcıyı aç (Ctrl+Space)", null, (_, _) => toggleLauncher());
        menu.Items.Add(Toggle("Cam efekti (yarı saydam)", () => _settings.Acrylic, v => _settings.Acrylic = v));
        menu.Items.Add(Toggle("Açık renk cam", () => _settings.LightGlass, v => _settings.LightGlass = v));
        menu.Items.Add(ScreenMenu());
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
        menu.Items.Add(Toggle("Dock'un eski görünümü (yüzen cam)", () => _settings.FloatingDock, v => _settings.FloatingDock = v));
        menu.Items.Add(Toggle("Windows ses kutusunu gizle", () => _settings.HideNativeOsd, v => _settings.HideNativeOsd = v));
        menu.Items.Add(Toggle("Pano geçmişi (yalnızca bellekte)", () => _settings.ClipboardHistory, v => _settings.ClipboardHistory = v));
        menu.Items.Add(Toggle("Bildirimleri adada göster", () => _settings.IslandNotifications, v =>
        {
            _settings.IslandNotifications = v;
            if (v && !NotificationService.Allowed)
                MessageBox.Show("Windows bildirimlere erişime izin vermiyor. Ayarlar > Gizlilik ve güvenlik > Bildirimler bölümünden masaüstü uygulamalarına izin verebilirsin.", "GlassIsland");
        }));
        menu.Items.Add(Toggle("Yeni sürümü haber ver", () => _settings.CheckUpdates, v => _settings.CheckUpdates = v));
        menu.Items.Add(Toggle("Windows ile başlat", () => _settings.StartWithWindows, v => _settings.StartWithWindows = v));
        menu.Items.Add(new ToolStripSeparator());
        AddHooks("Claude Code kancalarını", () => ClaudeSettings, json => ClaudeHookInstaller.IsInstalled(json, _settings.HookKey), ChangeHooks);
        AddHooks("Codex izin kancasını", () => CodexHooks, json => ClaudeHookInstaller.IsCodexInstalled(json, _settings.HookKey), ChangeCodexHook);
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

        ToolStripMenuItem ScreenMenu()
        {
            var item = new ToolStripMenuItem("Adanın ekranı");
            menu.Opening += (_, _) =>
            {
                item.DropDownItems.Clear();
                Add("Ana ekran", "");
                foreach (var screen in Screen.AllScreens)
                    Add($"{screen.DeviceName.TrimStart('\\', '.')} · {screen.Bounds.Width}×{screen.Bounds.Height}", screen.DeviceName);
            };
            return item;

            void Add(string text, string name) => item.DropDownItems.Add(new ToolStripMenuItem(text, null, (_, _) =>
            {
                _settings.IslandScreen = name;
                _onChanged(_settings);
            }) { Checked = string.Equals(_settings.IslandScreen, name, StringComparison.OrdinalIgnoreCase) });
        }

        void AddHooks(string name, Func<string> path, Func<string?, bool> isInstalled, Action<bool> change)
        {
            var item = new ToolStripMenuItem();
            bool installed = false;
            menu.Opening += (_, _) =>
            {
                try { installed = isInstalled(ReadSettings(path())); }
                catch { installed = false; } // Tıklanınca okuma hatasını göster.
                item.Text = name + (installed ? " kaldır" : " kur");
            };
            item.Click += (_, _) => change(installed);
            menu.Items.Add(item);
        }
    }

    internal void ShowMenu() => _icon.ContextMenuStrip?.Show(Cursor.Position, ToolStripDropDownDirection.AboveRight);

    static string ClaudeSettings => Path.Combine(ClaudeWatcher.ConfigDir, "settings.json");
    static string CodexHooks => Path.Combine(Path.GetDirectoryName(CliWatcher.Sessions)!, "hooks.json");

    static string? ReadSettings(string path)
    {
        try { return File.ReadAllText(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    void ChangeHooks(bool remove)
    {
        bool keptForeignStatusLine = false;
        ChangeFile("Claude", ClaudeSettings, json => remove ? ClaudeHookInstaller.Uninstall(json)
            : ClaudeHookInstaller.Install(json, _settings.HookKey, out keptForeignStatusLine), () =>
        {
            var message = remove ? "Claude Code kancaları kaldırıldı."
                : "Claude Code kancaları kuruldu. İzin istekleri artık adada da görünür. Açık Claude Code oturumlarını yeniden başlatın.";
            if (keptForeignStatusLine)
                message += "\nClaude limitlerini göstermek için GlassIsland durum satırı gerekir. Mevcut durum satırınız değiştirilmedi.";
            return message;
        });
    }

    void ChangeCodexHook(bool remove) => ChangeFile("Codex", CodexHooks,
        json => remove ? ClaudeHookInstaller.UninstallCodex(json) : ClaudeHookInstaller.InstallCodex(json, _settings.HookKey),
        () => remove ? "Codex izin kancası kaldırıldı."
            : "Codex izin kancası kuruldu. Çalışması için Codex'te /hooks yazıp kancayı bir kez onaylayın.");

    static void ChangeFile(string tool, string path, Func<string?, string> change, Func<string> done)
    {
        try
        {
            var original = ReadSettings(path);
            var updated = change(original);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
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
            MessageBox.Show(done(), "GlassIsland");
        }
        catch (Exception e)
        {
            MessageBox.Show($"{tool} ayarları güncellenemedi.\n" + e.Message, "GlassIsland", MessageBoxButtons.OK, MessageBoxIcon.Error);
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
