using System;
using System.IO;
using System.Windows.Forms;
using GlassIsland.App.Services;
using GlassIsland.Core;

namespace GlassIsland.App;

/// <summary>Claude Code ve Codex ayar dosyalarına GlassIsland kancalarını ekler, kaldırır.</summary>
internal static class HookSetup
{
    internal static bool ClaudeInstalled(string key) => Installed(() => ClaudeHookInstaller.IsInstalled(ReadSettings(ClaudeSettings), key));
    internal static bool CodexInstalled(string key) => Installed(() => ClaudeHookInstaller.IsCodexInstalled(ReadSettings(CodexHooks), key));

    internal static bool ClaudeNeedsUpdate(string key) => Installed(() => ClaudeHookInstaller.NeedsUpdate(ReadSettings(ClaudeSettings), key));

    static bool Installed(Func<bool> read)
    {
        try { return read(); }
        catch { return false; } // Değiştirilirken okuma hatasını göster.
    }

    static string ClaudeSettings => Path.Combine(ClaudeWatcher.ConfigDir, "settings.json");
    static string CodexHooks => Path.Combine(Path.GetDirectoryName(CliWatcher.Sessions)!, "hooks.json");

    static string? ReadSettings(string path)
    {
        try { return File.ReadAllText(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    internal static void ChangeClaude(string key, bool remove)
    {
        bool keptForeignStatusLine = false;
        ChangeFile("Claude", ClaudeSettings, json => remove ? ClaudeHookInstaller.Uninstall(json)
            : ClaudeHookInstaller.Install(json, key, out keptForeignStatusLine), () =>
        {
            var message = remove ? Lang.T("Claude Code kancaları kaldırıldı.")
                : Lang.T("Claude Code kancaları kuruldu. İzin istekleri ve sorular artık adada da görünür. Açık Claude Code oturumlarını yeniden başlatın.");
            if (keptForeignStatusLine)
                message += "\n" + Lang.T("Claude limitlerini göstermek için GlassIsland durum satırı gerekir. Mevcut durum satırınız değiştirilmedi.");
            return message;
        });
    }

    internal static void ChangeCodex(string key, bool remove) => ChangeFile("Codex", CodexHooks,
        json => remove ? ClaudeHookInstaller.UninstallCodex(json) : ClaudeHookInstaller.InstallCodex(json, key),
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
}
