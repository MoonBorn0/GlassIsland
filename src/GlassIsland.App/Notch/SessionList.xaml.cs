using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GlassIsland.Core;
using Button = System.Windows.Controls.Button;
using Cursors = System.Windows.Input.Cursors;
using UserControl = System.Windows.Controls.UserControl;

namespace GlassIsland.App.Notch;

/// <summary>Claude ve Codex oturumları; biten oturumun son mesajı buradan okunur.</summary>
internal partial class SessionList : UserControl
{
    /// <summary>Kullanıcı oturumun penceresini istedi.</summary>
    public event Action<AiSession>? Activated;

    IReadOnlyList<AiSession> _sessions = [];
    string[]? _shown;
    (string Source, string Id)? _open;

    public SessionList()
    {
        InitializeComponent();
        Lang.Changed += () => _shown = null;
    }

    public void ShowList()
    {
        CloseMessage();
        ListScroll.ScrollToTop();
    }

    /// <summary>Ada her yenilendiğinde çağrılır; satırlar yalnızca görünen bir şey değişince yeniden kurulur.</summary>
    public void Update(IReadOnlyList<AiSession> sessions, DateTime now)
    {
        _sessions = sessions;
        // Yeni istem yazıldıysa eski mesaj ekranda kalmasın.
        if (_open is { } open && !sessions.Any(s => (s.Source, s.Id) == open && s.Message != null)) CloseMessage();
        var shown = sessions.Select(s => $"{s.Source}|{s.Id}|{s.Folder}|{s.CanFocus}|{s.Message != null}|{s.State}|{StateText(s, now)}").ToArray();
        if (_shown != null && shown.SequenceEqual(_shown)) return;
        _shown = shown;
        Rows.Children.Clear();
        foreach (var session in sessions) Rows.Children.Add(Row(session, now));
        Empty.Visibility = sessions.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    static string StateText(AiSession session, DateTime now) => session.State switch
    {
        AiState.Waiting => Lang.T("Seni bekliyor"),
        AiState.Running => Lang.T("Çalışıyor"),
        AiState.Done => Lang.T("Bitti") + " · " + LimitFormatter.Remaining(now, session.UpdatedAt),
        _ => Lang.T("Hata") + " · " + LimitFormatter.Remaining(now, session.UpdatedAt),
    };

    Border Row(AiSession session, DateTime now)
    {
        var dot = new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = AiRow.BrushFor(session.State), VerticalAlignment = VerticalAlignment.Center };
        var state = Text(StateText(session, now), 0.6);
        if (session.State == AiState.Waiting) (state.FontWeight, state.Opacity) = (FontWeights.SemiBold, 1);
        var source = Text(session.Source, 0.6);
        var name = new TextBlock
        {
            Text = session.Folder ?? session.Source, FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
        };

        var content = new DockPanel();
        content.Children.Add(dot);
        if (session.Message != null)
        {
            var read = new Button { Style = (Style)FindResource("PanelButton"), Content = Lang.T("Son mesaj"), FontSize = 11, Width = 84, Height = 22, Focusable = false, Margin = new Thickness(8, 0, 0, 0) };
            read.Click += (_, _) => OpenMessage(session.Source, session.Id);
            DockPanel.SetDock(read, System.Windows.Controls.Dock.Right);
            content.Children.Add(read);
        }
        DockPanel.SetDock(state, System.Windows.Controls.Dock.Right);
        content.Children.Add(state);
        var title = new Grid { HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
        title.ColumnDefinitions.Add(new ColumnDefinition());
        title.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(source, 1);
        title.Children.Add(name);
        if (session.Folder != null) title.Children.Add(source);
        content.Children.Add(title);

        var row = new Border { Style = (Style)Resources["Row"], Child = content };
        if (!session.CanFocus) return row;
        row.Cursor = Cursors.Hand;
        row.ToolTip = Lang.T("Penceresini öne getir");
        row.MouseLeftButtonUp += (_, e) =>
        {
            Activated?.Invoke(session);
            e.Handled = true;
        };
        return row;
    }

    static TextBlock Text(string text, double opacity) => new()
    {
        Text = text, FontSize = 11.5, Opacity = opacity, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
    };

    void OpenMessage(string source, string id)
    {
        if (_sessions.FirstOrDefault(s => s.Source == source && s.Id == id) is not { Message: { } message } session) return;
        _open = (source, id);
        MessageTitle.Text = session.Folder is { } folder ? $"{folder} · {source}" : source;
        MessageText.Text = message;
        MessageScroll.ScrollToTop();
        ListView.Visibility = Visibility.Collapsed;
        MessageView.Visibility = Visibility.Visible;
    }

    void CloseMessage()
    {
        _open = null;
        MessageText.Text = "";
        MessageView.Visibility = Visibility.Collapsed;
        ListView.Visibility = Visibility.Visible;
    }

    void Back_Click(object sender, RoutedEventArgs e) => CloseMessage();

    void Scroll_Wheel(object sender, MouseWheelEventArgs e)
    {
        var scroll = (ScrollViewer)sender;
        e.Handled = true;
        if (scroll.ScrollableHeight > 0) scroll.ScrollToVerticalOffset(scroll.VerticalOffset - e.Delta / 2.0);
        else RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
    }
}
