using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace GlassIsland.App.Dock;

internal sealed class NotificationPanel : StackPanel
{
    sealed record Notice(uint Id, DateTimeOffset Time, string App, string Body);

    readonly StackPanel _rows = new();
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(3) };
    readonly Style _action;
    readonly Button _refresh;
    readonly TextBlock _status;
    Notice[]? _snapshot;
    bool _busy;

    internal NotificationPanel(bool light, Style action)
    {
        _action = action;
        Margin = new Thickness(4, 8, 4, 2);
        TextElement.SetForeground(this, light ? Brushes.Black : Brushes.White);
        var header = new DockPanel();
        _refresh = Command("Yenile", (_, _) => Read());
        DockPanel.SetDock(_refresh, System.Windows.Controls.Dock.Right);
        header.Children.Add(_refresh);
        header.Children.Add(new TextBlock
        {
            Text = "Bildirimler", FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center, FontSize = 14
        });
        Children.Add(header);
        _status = Label("Bildirimler alınıyor…");
        Children.Add(_status);
        Children.Add(new ScrollViewer
        {
            MaxHeight = 168, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = _rows
        });
        _timer.Tick += (_, _) => Read();
        Loaded += (_, _) => Read();
        Unloaded += (_, _) => { _timer.Stop(); ClearRows(); };
    }

    Button Command(string label, RoutedEventHandler handler)
    {
        var button = new Button
        {
            Style = _action, Content = label, Padding = new Thickness(9, 5, 9, 5),
            Foreground = TextElement.GetForeground(this), Margin = new Thickness(0, 3, 0, 3)
        };
        button.Click += handler;
        return button;
    }

    static TextBlock Label(string text) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 4, 4)
    };

    void ClearRows()
    {
        _snapshot = null;
        _rows.Children.Clear();
    }

    void ShowStatus(string text)
    {
        _status.Text = text;
        _status.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    void PermissionSettings(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:privacy-notifications") { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            ShowStatus("Windows Ayarları’nda Gizlilik bölümünden bildirim erişimini açın.");
        }
    }

    async void Read(bool request = false, uint? dismiss = null)
    {
        if (_busy || !IsLoaded) return;
        _busy = true;
        _refresh.IsEnabled = false;
        _rows.IsEnabled = false;
        _timer.Stop();
        try
        {
            uint length = 0;
            if (GetCurrentPackageFullName(ref length, IntPtr.Zero) == 15700 /* APPMODEL_ERROR_NO_PACKAGE */)
            {
                _refresh.Visibility = Visibility.Collapsed;
                ShowStatus("Bildirimleri görmek için GlassIsland’ın MSIX sürümünü yükleyip Başlat’tan açın.");
                return;
            }
            var listener = UserNotificationListener.Current;
            var access = request ? await listener.RequestAccessAsync() : listener.GetAccessStatus();
            if (!IsLoaded) return;
            if (access != UserNotificationListenerAccessStatus.Allowed)
            {
                ClearRows();
                if (access == UserNotificationListenerAccessStatus.Unspecified)
                {
                    ShowStatus("GlassIsland diğer uygulamaların bildirimlerini bu panelde gösterir. İçerik diske kaydedilmez.");
                    _rows.Children.Add(Command("Bildirimlere erişim iste", (_, _) => Read(true)));
                }
                else
                {
                    ShowStatus("Bildirim erişimi kapalı. Windows gizlilik ayarlarından GlassIsland’a izin verebilirsiniz.");
                    _rows.Children.Add(Command("Bildirim izinleri", PermissionSettings));
                }
                return;
            }

            if (dismiss.HasValue) listener.RemoveNotification(dismiss.Value);
            var notices = await listener.GetNotificationsAsync(NotificationKinds.Toast);
            if (!IsLoaded) return;
            var current = notices.OrderByDescending(n => n.CreationTime).Select(Describe)
                .OfType<Notice>().Take(25).ToArray();
            ShowStatus(current.Length == 0 ? "Yeni bildirim yok." : "");
            if (_snapshot == null || !_snapshot.SequenceEqual(current))
            {
                ClearRows();
                _snapshot = current;
                foreach (var notice in current) AddNotice(notice);
            }
            _timer.Start();
        }
        catch (Exception)
        {
            if (!IsLoaded) return;
            ClearRows();
            ShowStatus(dismiss.HasValue ? "Bildirim kapatılamadı. Listeyi yenileyin."
                : "Bildirimler okunamadı. Erişim iznini kontrol edip yeniden deneyin.");
            _rows.Children.Add(Command("Bildirim izinleri", PermissionSettings));
        }
        finally
        {
            _busy = false;
            _refresh.IsEnabled = true;
            _rows.IsEnabled = true;
        }
    }

    static Notice? Describe(UserNotification notification)
    {
        try
        {
            var binding = notification.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric);
            var body = binding == null ? "" : string.Join(" · ", binding.GetTextElements().Select(t => t.Text));
            return new(notification.Id, notification.CreationTime, notification.AppInfo.DisplayInfo.DisplayName, body);
        }
        catch (Exception)
        {
            // A toast may have expired while its content was being read.
            return null;
        }
    }

    void AddNotice(Notice notice)
    {
        var row = new DockPanel { Margin = new Thickness(0, 3, 2, 3) };
        var close = Command("×", (_, _) => Read(dismiss: notice.Id));
        close.VerticalAlignment = VerticalAlignment.Top;
        close.FontSize = 16;
        close.ToolTip = "Windows bildirim merkezinden kaldır";
        AutomationProperties.SetName(close, notice.App + " bildirimini kaldır");
        DockPanel.SetDock(close, System.Windows.Controls.Dock.Right);
        row.Children.Add(close);
        var text = new StackPanel();
        var time = notice.Time.LocalDateTime;
        var stamp = time.ToString(time.Date == DateTime.Today ? "HH:mm" : "dd.MM HH:mm");
        var heading = Label($"{notice.App}   ·   {stamp}");
        heading.FontWeight = FontWeights.SemiBold;
        text.Children.Add(heading);
        if (notice.Body.Length > 0) text.Children.Add(Label(notice.Body));
        row.Children.Add(text);
        _rows.Children.Add(row);
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    static extern int GetCurrentPackageFullName(ref uint length, IntPtr name);
}
