using System;
using System.IO;
using System.Linq;
using System.Security;
using Microsoft.Win32;
using GlassIsland.Core;

namespace GlassIsland.App.Services;

/// <summary>Adada gösterilen uygulamaların Windows kutusunu ve bildirim sesini yönetir.</summary>
internal sealed class BannerMuter(AppSettings settings, Action save, string root = BannerMuter.Root) : IDisposable
{
    internal const string Root = @"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings";
    readonly object _gate = new();
    bool _active;
    bool _disposed;

    public void Mute(string[] seen)
    {
        lock (_gate)
        {
            if (_disposed) return;
            var added = false;
            if (!_active)
            {
                foreach (var app in Apps())
                {
                    SetMuted(app);
                    added |= MuteSound(app);
                }
                _active = true;
            }

            foreach (var app in seen.Where(a => !string.IsNullOrEmpty(a)).Distinct())
            {
                added |= MuteSound(app);
                if (Apps().Contains(app, StringComparer.Ordinal)) continue;
                try
                {
                    using var key = Registry.CurrentUser.OpenSubKey(KeyPath(app), writable: true)
                        ?? Registry.CurrentUser.CreateSubKey(KeyPath(app));
                    if (Convert.ToInt32(key.GetValue("ShowBanner", 1)) == 0) continue;
                    key.SetValue("ShowBanner", 0, RegistryValueKind.DWord);
                    settings.MutedBanners = string.Join('|', Apps().Append(app));
                    added = true;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (SecurityException) { }
            }
            if (added) save();
        }
    }

    public void Restore()
    {
        lock (_gate)
        {
            if (!_active || _disposed) return;
            foreach (var app in Apps())
            {
                try
                {
                    using var key = Registry.CurrentUser.OpenSubKey(KeyPath(app), writable: true);
                    if (key != null && Convert.ToInt32(key.GetValue("ShowBanner", 1)) == 0)
                        key.DeleteValue("ShowBanner", throwOnMissingValue: false);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (SecurityException) { }
            }
            foreach (var app in SoundApps())
            {
                try
                {
                    using var key = Registry.CurrentUser.OpenSubKey(KeyPath(app), writable: true);
                    if (key?.GetValue("SoundFile") is "") key.DeleteValue("SoundFile", throwOnMissingValue: false);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (SecurityException) { }
            }
            _active = false;
        }
    }

    void SetMuted(string app)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath(app), writable: true)
                ?? Registry.CurrentUser.CreateSubKey(KeyPath(app));
            key.SetValue("ShowBanner", 0, RegistryValueKind.DWord);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (SecurityException) { }
    }

    /// <summary>Boş SoundFile, Windows ayarlarındaki "bildirim gelince ses çal" kapalı demektir. Kullanıcının kendi seçimi korunur.</summary>
    bool MuteSound(string app)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(KeyPath(app));
            if (key.GetValue("SoundFile") != null) return false;
            key.SetValue("SoundFile", "", RegistryValueKind.String);
            if (SoundApps().Contains(app, StringComparer.Ordinal)) return false;
            settings.MutedSounds = string.Join('|', SoundApps().Append(app));
            return true;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (SecurityException) { }
        return false;
    }

    string KeyPath(string app) => root.TrimEnd('\\') + "\\" + app;
    string[] Apps() => settings.MutedBanners.Split('|', StringSplitOptions.RemoveEmptyEntries);
    string[] SoundApps() => settings.MutedSounds.Split('|', StringSplitOptions.RemoveEmptyEntries);

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            Restore();
            _disposed = true;
        }
    }
}
