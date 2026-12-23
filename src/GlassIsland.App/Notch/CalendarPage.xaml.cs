using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GlassIsland.App.Services;
using GlassIsland.Core;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using UserControl = System.Windows.Controls.UserControl;

namespace GlassIsland.App.Notch;

internal partial class CalendarPage : UserControl, INotchPage
{
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(15) };
    CalendarService? _calendar;
    DateTime _today, _month;
    DateTime? _selected;
    bool _active, _setup;

    public CalendarPage()
    {
        InitializeComponent();
        // Kaydedilen bağlantı Ctrl+Z ile geri getirilemesin.
        Input.Input.IsUndoEnabled = false;
        UpdateWeekdays();
        Lang.Changed += () => { UpdateWeekdays(); Rebuild(DateTime.Now); };
        _timer.Tick += (_, _) =>
        {
            var now = DateTime.Now;
            if (_today != now.Date) Rebuild(now);
        };
        Input.Submit = text =>
        {
            if (_calendar == null) return false;
            if (!_calendar.Set(text))
            {
                ShowError();
                return false;
            }
            _setup = false;
            Input.RaiseEvent(new RoutedEventArgs(EditBox.EditEnded));
            return true;
        };
    }

    void UpdateWeekdays()
    {
        Weekdays.Children.Clear();
        foreach (char letter in Lang.T("PSÇPCCP"))
            Weekdays.Children.Add(new TextBlock { Text = letter.ToString(), FontSize = 10, TextAlignment = TextAlignment.Center });
    }

    public CalendarService Calendar
    {
        set
        {
            if (_calendar != null) _calendar.Changed -= CalendarChanged;
            _calendar = value;
            value.Changed += CalendarChanged;
            Rebuild(DateTime.Now);
        }
    }

    public bool Active
    {
        get => _active;
        set
        {
            if (_active == value) return;
            _active = value;
            _timer.IsEnabled = value;
            Rebuild(DateTime.Now);
        }
    }

    void CalendarChanged() => Dispatcher.BeginInvoke(() => Rebuild(DateTime.Now));

    void Rebuild(DateTime now)
    {
        if (!_active || _calendar == null) return;
        if (_month == default || (_selected == null && _month.Year == _today.Year && _month.Month == _today.Month))
            _month = new DateTime(now.Year, now.Month, 1);
        _today = now.Date;
        MonthTitle.Content = _month.ToString("MMMM yyyy", Lang.Culture);
        var days = MonthGrid.Build(_month.Year, _month.Month);
        var events = _calendar.Events(days[0].ToDateTime(TimeOnly.MinValue), days[^1].ToDateTime(TimeOnly.MinValue).AddDays(1));
        Days.Children.Clear();
        foreach (var day in days)
        {
            var date = day.ToDateTime(TimeOnly.MinValue);
            bool any = events.Any(e => e.Start.Date == date || (e.Start < date && e.End > date));
            Days.Children.Add(DayButton(date, any));
        }

        bool connected = _calendar.Label != null;
        bool setup = _setup || !connected;
        Setup.Visibility = setup ? Visibility.Visible : Visibility.Collapsed;
        Agenda.Visibility = setup ? Visibility.Collapsed : Visibility.Visible;
        Footer.Visibility = Remove.Visibility = connected ? Visibility.Visible : Visibility.Collapsed;
        SourceLabel.Text = _calendar.Label;
        ShowError();
        Rows.Children.Clear();
        if (setup) return;
        var from = _selected ?? now;
        var to = _selected?.AddDays(1) ?? now.AddDays(30);
        var items = _calendar.Events(from, to);
        foreach (var item in items.Take(_selected == null ? 20 : items.Count)) Rows.Children.Add(Row(item));
        Empty.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void ShowError()
    {
        ErrorText.Text = _calendar?.Error;
        ErrorText.Visibility = string.IsNullOrEmpty(ErrorText.Text) ? Visibility.Collapsed : Visibility.Visible;
    }

    Button DayButton(DateTime date, bool any)
    {
        var content = new Grid { Width = 24, Height = 14 };
        var number = new TextBlock { Text = date.Day.ToString(Lang.Culture), TextAlignment = TextAlignment.Center, FontSize = 10 };
        if (date == _today) number.Foreground = Brushes.Black;
        var circle = new Border { Width = 14, CornerRadius = new CornerRadius(7), Child = number };
        if (date == _today) circle.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
        content.Children.Add(circle);
        if (any) content.Children.Add(new TextBlock
        {
            Text = "•", FontSize = 10, HorizontalAlignment = HorizontalAlignment.Right,
        });
        var button = new Button
        {
            Style = (Style)FindResource("PanelButton"), Margin = new Thickness(0), Content = content,
            Opacity = date.Month == _month.Month ? 1 : 0.35,
        };
        if (date != _selected) button.Background = Brushes.Transparent;
        button.Click += (_, _) =>
        {
            _selected = _selected == date ? null : date;
            Scroll.ScrollToTop();
            Rebuild(DateTime.Now);
        };
        return button;
    }

    FrameworkElement Row(CalendarEvent item)
    {
        var date = _selected ?? (item.Start.Date < _today ? _today : item.Start.Date);
        string day = date == _today ? Lang.T("Bugün") : date == _today.AddDays(1) ? Lang.T("Yarın") : date.ToString("d MMM ddd", Lang.Culture);
        string tip = item.Title + "\n" + item.Start.ToString("d MMMM yyyy dddd", Lang.Culture);
        if (!string.IsNullOrWhiteSpace(item.Location)) tip += "\n" + item.Location;
        var row = new DockPanel { Height = 25, ToolTip = tip, Background = Brushes.Transparent };
        row.Children.Add(new TextBlock { Text = day, Width = 63, FontSize = 10.5, Opacity = 0.65, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(new TextBlock
        {
            Text = item.AllDay ? Lang.T("Tüm gün") : item.Start.ToString("HH:mm", Lang.Culture),
            Width = 49, FontSize = 11, VerticalAlignment = VerticalAlignment.Center,
        });
        row.Children.Add(new TextBlock
        {
            Text = item.Title, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
        });
        return row;
    }

    void Previous_Click(object sender, RoutedEventArgs e) => ChangeMonth(_month.AddMonths(-1));
    void Next_Click(object sender, RoutedEventArgs e) => ChangeMonth(_month.AddMonths(1));
    void Today_Click(object sender, RoutedEventArgs e) => ChangeMonth(default);

    void ChangeMonth(DateTime month)
    {
        _month = month;
        _selected = null;
        Scroll.ScrollToTop();
        Rebuild(DateTime.Now);
    }

    void Setup_Click(object sender, RoutedEventArgs e)
    {
        _setup = !_setup;
        if (!_setup)
        {
            Input.Clear();
            Input.RaiseEvent(new RoutedEventArgs(EditBox.EditEnded));
        }
        Rebuild(DateTime.Now);
    }

    void Remove_Click(object sender, RoutedEventArgs e)
    {
        Input.Clear();
        Input.RaiseEvent(new RoutedEventArgs(EditBox.EditEnded));
        _calendar?.Clear();
    }

    void Scroll_Wheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        if (Scroll.ScrollableHeight > 0) Scroll.ScrollToVerticalOffset(Scroll.VerticalOffset - e.Delta / 2.0);
        else RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
    }
}
