using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GlassIsland.Core;
using UserControl = System.Windows.Controls.UserControl;

namespace GlassIsland.App.Notch;

/// <summary>Claude ve Codex oturumları; satıra tıklanınca adımlar ve biten işin son mesajı açılır.</summary>
internal partial class SessionList : UserControl
{
    static readonly SolidColorBrush PendingBarBrush = Frozen(0x40, 0x80, 0x80, 0x80);

    /// <summary>Kullanıcı oturumun penceresini istedi.</summary>
    public event Action<AiSession>? Activated;

    IReadOnlyList<AiSession> _sessions = [];
    string[]? _shown;
    (string Source, string Id)? _open;
    string? _detailSignature;
    int _activeStep = -1;

    public SessionList()
    {
        InitializeComponent();
        Lang.Changed += () => { _shown = null; _detailSignature = null; };
    }

    public void ShowList()
    {
        CloseDetail();
        ListScroll.ScrollToTop();
    }

    /// <summary>Geçen süre: 1 saatten kısa ise "3:12", uzunsa "1:02:09"; başlangıç yoksa ya da gelecekteyse null.</summary>
    internal static string? FormatElapsed(DateTime? startedAt, DateTime end)
    {
        if (startedAt is not { } start) return null;
        var span = end - start;
        if (span < TimeSpan.Zero) return null;
        return span >= TimeSpan.FromHours(1)
            ? $"{(int)span.TotalHours}:{span.Minutes:D2}:{span.Seconds:D2}"
            : $"{span.Minutes}:{span.Seconds:D2}";
    }

    /// <summary>Ada her yenilendiğinde çağrılır; satırlar yalnızca görünen bir şey değişince yeniden kurulur.</summary>
    public void Update(IReadOnlyList<AiSession> sessions, DateTime now)
    {
        _sessions = sessions;
        if (_open is { } open)
        {
            if (sessions.FirstOrDefault(s => (s.Source, s.Id) == open) is { } current) RefreshDetail(current, now, opened: false);
            else CloseDetail();
        }
        var shown = sessions.Select(s => $"{s.Source}|{s.Id}|{s.Folder}|{s.State}|{StateText(s, now)}").ToArray();
        if (_shown != null && shown.SequenceEqual(_shown)) return;
        _shown = shown;
        Rows.Children.Clear();
        foreach (var session in sessions) Rows.Children.Add(Row(session, now));
        Empty.Visibility = sessions.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    static string StateText(AiSession session, DateTime now) => session.State switch
    {
        AiState.Waiting => Lang.T("Seni bekliyor"),
        AiState.Running => session.Progress?.Count is { } c ? $"{c} · {Lang.T("Çalışıyor")}" : Lang.T("Çalışıyor"),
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
        row.MouseLeftButtonUp += (_, e) =>
        {
            OpenDetail(session.Source, session.Id);
            e.Handled = true;
        };
        return row;
    }

    static TextBlock Text(string text, double opacity) => new()
    {
        Text = text, FontSize = 11.5, Opacity = opacity, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
    };

    void OpenDetail(string source, string id)
    {
        if (_sessions.FirstOrDefault(s => s.Source == source && s.Id == id) is not { } session) return;
        _open = (source, id);
        _detailSignature = null;
        _activeStep = -1;
        ListView.Visibility = Visibility.Collapsed;
        DetailView.Visibility = Visibility.Visible;
        RefreshDetail(session, DateTime.UtcNow, opened: true);
    }

    void RefreshDetail(AiSession session, DateTime now, bool opened)
    {
        DetailTitle.Text = session.Folder is { } folder ? $"{folder} · {session.Source}" : session.Source;
        DetailFocus.Visibility = session.CanFocus ? Visibility.Visible : Visibility.Collapsed;
        bool finished = session.State is AiState.Done or AiState.Error;
        string? elapsed = FormatElapsed(session.Progress?.StartedAt, finished ? session.UpdatedAt : now);
        DetailElapsed.Text = elapsed ?? "";
        DetailElapsed.Visibility = elapsed != null ? Visibility.Visible : Visibility.Collapsed;

        string sig = DetailSignature(session);
        if (!opened && sig == _detailSignature) return;
        _detailSignature = sig;

        var steps = session.Progress?.Steps;
        bool hasSteps = steps is { Count: > 0 };
        var sourceBrush = SourceIcons.BrushFor(session.Source);
        DetailBar.Children.Clear();
        DetailBar.Visibility = hasSteps ? Visibility.Visible : Visibility.Collapsed;
        if (hasSteps)
        {
            foreach (var step in steps!)
            {
                DetailBar.Children.Add(new Border
                {
                    Height = 3,
                    CornerRadius = new CornerRadius(1.5),
                    Margin = new Thickness(2, 0, 2, 0),
                    Background = step.State == AiStepState.Pending ? PendingBarBrush : sourceBrush,
                    Opacity = step.State == AiStepState.Active ? 0.55 : 1,
                });
            }
        }

        DetailBody.Children.Clear();
        string? message = finished && !string.IsNullOrWhiteSpace(session.Message) ? session.Message : null;
        if (message != null)
        {
            DetailBody.Children.Add(new TextBlock
            {
                Text = message,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = hasSteps ? new Thickness(0, 0, 0, 6) : default,
            });
        }

        int activeIndex = -1;
        FrameworkElement? activeRow = null;
        if (hasSteps)
        {
            for (int i = 0; i < steps!.Count; i++)
            {
                var step = steps[i];
                var row = StepRow(step);
                DetailBody.Children.Add(row);
                if (activeIndex < 0 && step.State == AiStepState.Active)
                {
                    activeIndex = i;
                    activeRow = row;
                }
            }
        }
        else if (message == null)
        {
            DetailBody.Children.Add(new TextBlock
            {
                Text = session.State == AiState.Running && session.Progress is { } p ? p.CurrentText : Lang.T("Adım listesi yok"),
                FontSize = 12,
                Opacity = 0.6,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
        }

        bool activeChanged = activeIndex >= 0 && activeIndex != _activeStep;
        _activeStep = activeIndex;
        if (opened) DetailScroll.ScrollToTop();
        if (activeRow != null && (opened || activeChanged)) ScrollStepIntoView(activeRow);
    }

    static string DetailSignature(AiSession session)
    {
        bool finished = session.State is AiState.Done or AiState.Error;
        var steps = session.Progress?.Steps;
        var sb = new StringBuilder();
        sb.Append(Lang.English ? 'E' : 'T').Append('\u001F')
          .Append(session.Source).Append('\u001F')
          .Append((int)session.State).Append('\u001F')
          .Append(finished ? session.Message : "").Append('\u001F')
          .Append(session.Progress?.Activity).Append('\u001F')
          .Append(steps?.Count ?? -1);
        if (steps != null)
            for (int i = 0; i < steps.Count; i++)
                sb.Append('\u001F').Append((int)steps[i].State).Append(':').Append(steps[i].Text);
        return sb.ToString();
    }

    static Grid StepRow(AiStep step)
    {
        var row = new Grid
        {
            Height = 20,
            Opacity = step.State switch { AiStepState.Active => 1, AiStepState.Done => 0.6, _ => 0.45 },
        };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        var glyph = new TextBlock
        {
            Text = step.State switch { AiStepState.Done => "✓", AiStepState.Active => "●", _ => "○" },
            FontSize = 11,
            TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var text = new TextBlock
        {
            Text = step.Text,
            FontSize = 12,
            FontWeight = step.State == AiStepState.Active ? FontWeights.SemiBold : FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = step.Text,
        };
        Grid.SetColumn(text, 1);
        row.Children.Add(glyph);
        row.Children.Add(text);
        return row;
    }

    void ScrollStepIntoView(FrameworkElement row)
    {
        DetailView.UpdateLayout();
        if (!DetailBody.IsVisible || DetailScroll.ViewportHeight <= 0) return;
        double top = row.TranslatePoint(new Point(0, 0), DetailBody).Y;
        double bottom = top + row.ActualHeight;
        double offset = DetailScroll.VerticalOffset;
        if (top < offset) DetailScroll.ScrollToVerticalOffset(top);
        else if (bottom > offset + DetailScroll.ViewportHeight) DetailScroll.ScrollToVerticalOffset(bottom - DetailScroll.ViewportHeight);
    }

    void CloseDetail()
    {
        _open = null;
        _detailSignature = null;
        _activeStep = -1;
        DetailBar.Children.Clear();
        DetailBody.Children.Clear();
        DetailView.Visibility = Visibility.Collapsed;
        ListView.Visibility = Visibility.Visible;
    }

    void Back_Click(object sender, RoutedEventArgs e) => CloseDetail();

    void Focus_Click(object sender, RoutedEventArgs e)
    {
        if (_open is { } open && _sessions.FirstOrDefault(s => (s.Source, s.Id) == open) is { CanFocus: true } session)
            Activated?.Invoke(session);
    }

    void Scroll_Wheel(object sender, MouseWheelEventArgs e)
    {
        var scroll = (ScrollViewer)sender;
        e.Handled = true;
        if (scroll.ScrollableHeight > 0) scroll.ScrollToVerticalOffset(scroll.VerticalOffset - e.Delta / 2.0);
        else RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
    }

    static SolidColorBrush Frozen(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }
}
