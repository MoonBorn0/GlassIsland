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
        _icon = new NotifyIcon
        {
            Icon = LoadIcon(),
            Text = "GlassIsland",
            ContextMenuStrip = BuildMenu(onExit, toggleLauncher),
            Visible = true,
        };
        Lang.Changed += () => _icon.ContextMenuStrip = BuildMenu(onExit, toggleLauncher);
        if (_settings.StartWithWindows) SetStartup(true); // exe taşındıysa yolu güncelle
    }

    ContextMenuStrip BuildMenu(Action onExit, Action toggleLauncher)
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
        menu.Items.Add(Toggle(Lang.T("Cam efekti (yarı saydam)"), () => _settings.Acrylic, v => _settings.Acrylic = v));
        menu.Items.Add(Toggle(Lang.T("Açık renk cam"), () => _settings.LightGlass, v => _settings.LightGlass = v));
        menu.Items.Add(ScreenMenu());
        menu.Items.Add(Submenu(Lang.T("Ada görünümü"),
            Choice(Lang.T("Vurgu rengi"), IslandLook.Accents.Select(a => (a.Key, a.Name)), () => _settings.Accent, v => _settings.Accent = v),
            Choice(Lang.T("Ada boyu"), IslandLook.Sizes.Select(s => (s.Key, s.Name)), () => _settings.IslandSize, v => _settings.IslandSize = v),
            Choice(Lang.T("Köşeler"), IslandLook.Corners.Select(c => (c.Key, c.Name)), () => _settings.IslandCorners, v => _settings.IslandCorners = v),
            Toggle(Lang.T("Evcil hayvan (Filiz)"), () => _settings.Pet, v => _settings.Pet = v)));
        menu.Items.Add(Toggle(Lang.T("Görev çubuğunu cam yap"), () => _settings.TaskbarTint, v => _settings.TaskbarTint = v));
        menu.Items.Add(Toggle(Lang.T("Dock (Windows görev çubuğu otomatik gizlenir)"), () => _settings.Dock, v =>
        {
            _settings.Dock = v;
            if (!v) _settings.ReplaceTaskbar = false;
        }));
        menu.Items.Add(Toggle(Lang.T("Windows görev çubuğunun yerini al"), () => _settings.Dock && _settings.ReplaceTaskbar, v =>
        {
            _settings.ReplaceTaskbar = v;
            if (v) _settings.Dock = true;
        }));
        menu.Items.Add(Toggle(Lang.T("Dock'un eski görünümü (yüzen cam)"), () => _settings.FloatingDock, v => _settings.FloatingDock = v));
        menu.Items.Add(Toggle(Lang.T("Windows ses kutusunu gizle"), () => _settings.HideNativeOsd, v => _settings.HideNativeOsd = v));
        menu.Items.Add(Toggle(Lang.T("Pano geçmişi (yalnızca bellekte)"), () => _settings.ClipboardHistory, v => _settings.ClipboardHistory = v));
        menu.Items.Add(Toggle(Lang.T("İndirmeleri adada göster"), () => _settings.ShowDownloads, v => _settings.ShowDownloads = v));
        menu.Items.Add(Toggle(Lang.T("Bildirimleri adada göster"), () => _settings.IslandNotifications, v =>
        {
            _settings.IslandNotifications = v;
            if (v && !NotificationService.Allowed)
                MessageBox.Show(Lang.T("Windows bildirimlere erişime izin vermiyor. Ayarlar > Gizlilik ve güvenlik > Bildirimler bölümünden masaüstü uygulamalarına izin verebilirsin."), "GlassIsland");
        }));
        menu.Items.Add(Toggle(Lang.T("Yeni sürümü haber ver"), () => _settings.CheckUpdates, v => _settings.CheckUpdates = v));
        menu.Items.Add(Toggle(Lang.T("Windows ile başlat"), () => _settings.StartWithWindows, v => _settings.StartWithWindows = v));
        menu.Items.Add(Choice("Dil / Language", new[] { ("", "Türkçe"), ("en", "English") }, () => _settings.Language, v => _settings.Language = v));
        menu.Items.Add(new ToolStripSeparator());
        AddHooks(Lang.T("Claude Code kancalarını kur"), Lang.T("Claude Code kancalarını kaldır"), () => ClaudeSettings, json => ClaudeHookInstaller.IsInstalled(json, _settings.HookKey), ChangeHooks);
        AddHooks(Lang.T("Codex izin kancasını kur"), Lang.T("Codex izin kancasını kaldır"), () => CodexHooks, json => ClaudeHookInstaller.IsCodexInstalled(json, _settings.HookKey), ChangeCodexHook);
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

        static ToolStripMenuItem Submenu(string text, params ToolStripItem[] items)
        {
            var item = new ToolStripMenuItem(text);
            item.DropDownItems.AddRange(items);
            return item;
        }

        ToolStripMenuItem Choice(string text, IEnumerable<(string Key, string Name)> options, Func<string> get, Action<string> set)
        {
            var items = options.Select(option => new ToolStripMenuItem(Lang.T(option.Name), null, (_, _) =>
            {
                set(option.Key);
                _onChanged(_settings);
            }) { Tag = option.Key }).ToArray();
            menu.Opening += (_, _) => { foreach (var item in items) item.Checked = (string)item.Tag! == get(); };
            return Submenu(text, items);
        }

        ToolStripMenuItem ScreenMenu()
        {
            var item = new ToolStripMenuItem(Lang.T("Adanın ekranı"));
            menu.Opening += (_, _) =>
            {
                item.DropDownItems.Clear();
                Add(Lang.T("Ana ekran"), "");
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

        void AddHooks(string install, string uninstall, Func<string> path, Func<string?, bool> isInstalled, Action<bool> change)
        {
            var item = new ToolStripMenuItem();
            bool installed = false;
            menu.Opening += (_, _) =>
            {
                try { installed = isInstalled(ReadSettings(path())); }
                catch { installed = false; } // Tıklanınca okuma hatasını göster.
                item.Text = installed ? uninstall : install;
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
            var message = remove ? Lang.T("Claude Code kancaları kaldırıldı.")
                : Lang.T("Claude Code kancaları kuruldu. İzin istekleri artık adada da görünür. Açık Claude Code oturumlarını yeniden başlatın.");
            if (keptForeignStatusLine)
                message += "\n" + Lang.T("Claude limitlerini göstermek için GlassIsland durum satırı gerekir. Mevcut durum satırınız değiştirilmedi.");
            return message;
        });
    }

    void ChangeCodexHook(bool remove) => ChangeFile("Codex", CodexHooks,
        json => remove ? ClaudeHookInstaller.UninstallCodex(json) : ClaudeHookInstaller.InstallCodex(json, _settings.HookKey),
        () => remove ? Lang.T("Codex izin kancası kaldırıldı.")
            : Lang.T("Codex izin kancası kuruldu. Çalışması için Codex'te /hooks yazıp kancayı bir kez onaylayın."));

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
                if (ReadSettings(path) != original) throw new IOException(Lang.T("Ayarlar değişti. Tekrar deneyin."));
                File.Move(temp, path, overwrite: original != null);
            }
            finally { File.Delete(temp); }
            MessageBox.Show(done(), "GlassIsland");
        }
        catch (Exception e)
        {
            MessageBox.Show(Lang.F("{0} ayarları güncellenemedi.", tool) + "\n" + e.Message, "GlassIsland", MessageBoxButtons.OK, MessageBoxIcon.Error);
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
        Lang.T("Ctrl+Space başka bir program tarafından kullanılıyor; başlatıcı kısayolu çalışmıyor."), ToolTipIcon.Warning);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
