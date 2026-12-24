using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GlassIsland.Core;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace GlassIsland.App.Services;

/// <summary>
/// Ayar açıksa yeni Windows bildirimlerini adada gösterir. Paketsiz uygulamada bildirim olayı kaydolmuyor
/// (0x80070490) ama liste okunabiliyor; bu yüzden liste iki saniyede bir okunur. İçerik saklanmaz.
/// </summary>
internal sealed class NotificationService(IslandWindow window, AppSettings settings) : IDisposable
{
    readonly NoticeTracker _tracker = new();
    readonly CancellationTokenSource _stop = new();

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
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
            while (await timer.WaitForNextTickAsync(_stop.Token)) await ReadAsync();
        }
        catch (OperationCanceledException) { }
    });

    async Task ReadAsync()
    {
        if (!settings.IslandNotifications || settings.DoNotDisturb || !Allowed) { _tracker.Reset(); return; }
        try
        {
            var toasts = await UserNotificationListener.Current.GetNotificationsAsync(NotificationKinds.Toast);
            var fresh = _tracker.New(toasts.Select(t => t.Id).ToList());
            if (fresh.Count == 0) return;
            var notices = toasts.Where(t => fresh.Contains(t.Id)).OrderBy(t => t.CreationTime).Select(Describe).OfType<AppNotice>().ToList();
            _ = window.Dispatcher.BeginInvoke(() =>
            {
                foreach (var notice in notices) window.Machine.ShowNotice(notice);
                window.Refresh();
            });
        }
        catch (Exception) { /* bildirim hizmeti o an yanıt vermedi; sonraki turda yeniden denenir */ }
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

    public void Dispose() => _stop.Cancel();
}
