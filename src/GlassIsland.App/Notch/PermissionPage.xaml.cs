using System;
using System.Windows;
using GlassIsland.Core;
using UserControl = System.Windows.Controls.UserControl;

namespace GlassIsland.App.Notch;

/// <summary>Claude ya da Codex'in izin isteği: çalışacak komutun tamamı ve karar düğmeleri.</summary>
internal partial class PermissionPage : UserControl
{
    public event Action<PermissionTicket, PermissionAnswer>? Answered;
    /// <summary>Kullanıcı adada karar vermeyip aracın kendi sorusuna dönmek istedi.</summary>
    public event Action<PermissionTicket>? TerminalRequested;

    PermissionTicket? _ticket;
    // Uzun komutun görünmeyen bir sonu olabilir: izin verme düğmesi metnin sonuna inilince açılır.
    bool _readToEnd;

    public PermissionPage()
    {
        InitializeComponent();
        Lang.Changed += UpdateTitle;
    }

    void UpdateTitle()
    {
        if (_ticket == null) return;
        var request = _ticket.Request;
        TitleText.Text = Lang.F("{0} izin istiyor · {1}", request.Source, request.Tool) +
            (request.Folder is { } folder ? $" · {folder}" : "");
    }

    /// <summary>Ada her yenilendiğinde (en geç 200 ms'de bir) çağrılır.</summary>
    public void Update(PermissionTicket ticket, int count, bool canAnswer)
    {
        if (ticket != _ticket)
        {
            _ticket = ticket;
            _readToEnd = false;
            UpdateTitle();
            BodyText.Text = ticket.Request.Text;
            Scroll.ScrollToTop();
        }
        else if (!_readToEnd && IsVisible)
        {
            // Kaydırma ölçüleri yeni metne göre olsun; öncekinin ölçüsüyle "okundu" sayılmasın.
            Scroll.UpdateLayout();
            _readToEnd = Scroll.ViewportHeight > 0 && Scroll.VerticalOffset >= Scroll.ScrollableHeight - 1;
        }
        CountText.Text = count > 1 ? Lang.F("{0} istek bekliyor", count) : "";
        DenyButton.IsEnabled = TerminalButton.IsEnabled = canAnswer;
        AllowButton.IsEnabled = canAnswer && _readToEnd;
        AllowButton.Content = _readToEnd || !canAnswer ? Lang.T("İzin ver") : Lang.T("Sonuna kaydır");
    }

    void Allow_Click(object sender, RoutedEventArgs e) => Answer(PermissionAnswer.Allow);
    void Deny_Click(object sender, RoutedEventArgs e) => Answer(PermissionAnswer.Deny);

    void Answer(PermissionAnswer answer)
    {
        if (_ticket is { } ticket) Answered?.Invoke(ticket, answer);
    }

    void Terminal_Click(object sender, RoutedEventArgs e)
    {
        if (_ticket is { } ticket) TerminalRequested?.Invoke(ticket);
    }
}
