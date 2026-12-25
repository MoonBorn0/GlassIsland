using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GlassIsland.Core;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace GlassIsland.App.Services;

/// <summary>
/// Ayar açıksa yeni Windows bildirimlerini adada gösterir. Paketsiz uygulamada bildirim olayı kaydolmuyor
/// (0x80070490) ama liste okunabiliyor. Her okuma Windows'a bir saniyeyi aşan disk işi yaptırdığından liste
/// yalnızca bildirim veritabanı değişince okunur (yalnızca tarihine ve boyutuna bakılır). İçerik saklanmaz.
/// </summary>
internal sealed class NotificationService(IslandWindow window, AppSettings settings) : IDisposable
{
    readonly NoticeTracker _tracker = new();
    readonly CancellationTokenSource _stop = new();
    readonly BannerMuter _bannerMuter = new(settings, () =>
    {
        try { _ = window.Dispatcher.BeginInvoke(() =>
        {
            try { settings.Save(AppSettings.DefaultPath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }); }
        catch (InvalidOperationException) { }
    });
    bool _allowed; // izni sormak da iş: varsa saniyede bir değil, yalnızca okumadan önce yeniden sorulur

    internal static bool Allowed
    {
        get
        {
            try { return UserNotificationListener.Current.GetAccessStatus() == UserNotificationListenerAccessStatus.Allowed; }
            catch (Exception) { return false; }
        }
    }

    public void Start() => _ = Task.Run(async () =>
    {
        try
        {
            var settledStamp = "";
            var lastRead = DateTime.MinValue;
            while (true)
            {
                _stop.Token.ThrowIfCancellationRequested();
                if (!settings.IslandNotifications || !(_allowed || (_allowed = Allowed)))
                {
                    _bannerMuter.Restore();
                    _tracker.Reset();
                    lastRead = DateTime.MinValue; // yeniden açılınca hemen okunsun
                    await Task.Delay(1000, _stop.Token);
                    continue;
                }
                _bannerMuter.Mute(Array.Empty<string>());
                if (settings.DoNotDisturb)
                {
                    _tracker.Reset();
                    lastRead = DateTime.MinValue;
                    await Task.Delay(1000, _stop.Token);
                    continue;
                }
                var stamp = DatabaseStamp();
                var now = DateTime.UtcNow;
                var due = stamp.Length == 0 ? now - lastRead >= TimeSpan.FromSeconds(2) : stamp != settledStamp || now - lastRead >= TimeSpan.FromSeconds(20);
                if (due)
                {
                    bool found;
                    do
                    {
                        lastRead = DateTime.UtcNow;
                        found = await ReadAsync();
                        if (found) await Task.Delay(1000, _stop.Token);
                    } while (found && settings.IslandNotifications && !settings.DoNotDisturb && Allowed);
                    // Okumanın kendisi de veritabanına yazdırır; kendi izimiz yeni bildirim sanılmasın.
                    settledStamp = await WaitForStableStampAsync(_stop.Token);
                }
                await Task.Delay(1000, _stop.Token);
            }
        }
        catch (OperationCanceledException) { }
    });

    async Task<bool> ReadAsync()
    {
        if (!settings.IslandNotifications || settings.DoNotDisturb || !(_allowed = Allowed)) { _tracker.Reset(); return false; }
        try
        {
            var toasts = await UserNotificationListener.Current.GetNotificationsAsync(NotificationKinds.Toast);
            // Adanın okuyamadığı bildirimler (ör. bazı sistem uyarıları) Windows kutusunda kalır.
            _bannerMuter.Mute(toasts.Select(t => Describe(t)?.AppId).OfType<string>().ToArray());
            var fresh = _tracker.New(toasts.Select(t => t.Id).ToList());
            if (fresh.Count == 0) return false;
            var notices = toasts.Where(t => fresh.Contains(t.Id)).OrderBy(t => t.CreationTime).Select(Describe).OfType<AppNotice>().ToList();
            _ = window.Dispatcher.BeginInvoke(() =>
            {
                foreach (var notice in notices) window.Machine.ShowNotice(notice);
                window.Refresh();
            });
            return true;
        }
        catch (Exception) { return false; }
    }

    static string DatabaseStamp()
    {
        try
        {
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Notifications");
            var database = Path.Combine(directory, "wpndatabase.db");
            var wal = database + "-wal";
            if (!File.Exists(database) || !File.Exists(wal)) return "";
            return $"{File.GetLastWriteTimeUtc(database).Ticks}:{File.GetLastWriteTimeUtc(wal).Ticks}:{new FileInfo(wal).Length}";
        }
        catch (IOException) { return ""; }
        catch (UnauthorizedAccessException) { return ""; }
    }

    static async Task<string> WaitForStableStampAsync(CancellationToken cancellationToken)
    {
        var started = DateTime.UtcNow;
        var previous = DatabaseStamp();
        var stableSince = DateTime.UtcNow;
        while (DateTime.UtcNow - started < TimeSpan.FromSeconds(4))
        {
            await Task.Delay(100, cancellationToken);
            var current = DatabaseStamp();
            if (current != previous) { previous = current; stableSince = DateTime.UtcNow; }
            else if (current.Length > 0 && DateTime.UtcNow - stableSince >= TimeSpan.FromMilliseconds(500)) return current;
        }
        return previous;
    }

    static AppNotice? Describe(UserNotification toast)
    {
        try
        {
            var text = toast.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric)
                ?.GetTextElements().Select(t => t.Text.Trim()).Where(s => s.Length > 0);
            return new(toast.AppInfo.DisplayInfo.DisplayName, string.Join("\n", text ?? Array.Empty<string>()), toast.AppInfo.AppUserModelId);
        }
        catch (Exception) { return null; } // bildirim okunurken kapanmış olabilir
    }

    /// <summary>Bildirimi gönderen uygulamayı, yük uyarısında Görev Yöneticisi'ni açar.</summary>
    internal static void Open(AppNotice notice)
    {
        try
        {
            if (notice.OpensTaskManager) Process.Start(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true })?.Dispose();
            else if (!string.IsNullOrEmpty(notice.AppId)) Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { @"shell:AppsFolder\" + notice.AppId } })?.Dispose();
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException) { }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _bannerMuter.Dispose();
    }
}
