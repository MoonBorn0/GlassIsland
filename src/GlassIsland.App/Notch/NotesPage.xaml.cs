using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GlassIsland.Core;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using FontFamily = System.Windows.Media.FontFamily;
using UserControl = System.Windows.Controls.UserControl;

namespace GlassIsland.App.Notch;

/// <summary>Notlar ve yapılacaklar. Tıklanan not yapıldı sayılır, yeniden tıklanınca geri açılır.</summary>
internal partial class NotesPage : UserControl, INotchPage
{
    static readonly SolidColorBrush RemindedBrush = new(Color.FromRgb(0xFF, 0xB5, 0x47));
    NoteList? _notes;
    // Hatırlatma saati seçilen not.
    NoteItem? _choosing;
    bool _active, _stale = true;

    public NotesPage()
    {
        InitializeComponent();
        Lang.Changed += () => { _stale = true; Rebuild(); };
        Input.Submit = text =>
        {
            var (note, at) = ReminderTime.Parse(text, DateTime.Now);
            if (_notes?.Add(note, at?.ToUniversalTime()) != true) return false;
            Scroll.ScrollToTop();
            return true;
        };
    }

    public NoteList Notes
    {
        set
        {
            _notes = value;
            value.Changed += () => { _stale = true; Rebuild(); };
        }
    }

    public bool Active
    {
        get => _active;
        set
        {
            if (_active == value) return;
            _active = value;
            _choosing = null;
            // "yarın" yazan saat bu arada bugüne dönmüş olabilir.
            _stale |= value;
            Rebuild();
        }
    }

    void Rebuild()
    {
        if (!_active || !_stale || _notes == null) return;
        _stale = false;
        Rows.Children.Clear();
        foreach (var item in _notes.Items) Rows.Children.Add(ReferenceEquals(item, _choosing) ? Choices(item) : Row(item));
        int done = _notes.Items.Count - _notes.OpenCount;
        Empty.Visibility = _notes.Items.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
        Bar.Visibility = done > 0 ? Visibility.Visible : Visibility.Collapsed;
        CountText.Text = Lang.F("{0} açık, {1} bitti", _notes.OpenCount, done);
    }

    FrameworkElement Row(NoteItem item)
    {
        var row = new DockPanel { Height = 28 };
        row.Children.Add(Icon("\uE711", Lang.T("Sil"), 0.6, System.Windows.Controls.Dock.Right, () => _notes!.Remove(item)));
        row.Children.Add(Icon(item.Done ? "\uE73E" : "\uEA3A", item.Done ? Lang.T("Yeniden aç") : Lang.T("Yapıldı"), 1, System.Windows.Controls.Dock.Left, () => _notes!.Toggle(item)));
        if (!item.Done)
        {
            row.Children.Add(Icon("\uEA8F", item.RemindAt == null ? Lang.T("Hatırlat") : Lang.T("Hatırlatmayı değiştir"), item.RemindAt == null ? 0.6 : 1,
                System.Windows.Controls.Dock.Right, () => Choose(item)));
            if (item.RemindAt is { } at)
            {
                var time = new TextBlock
                {
                    Text = ReminderTime.Format(at.ToLocalTime(), DateTime.Now), FontSize = 12, Margin = new Thickness(4, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center, Opacity = item.Reminded ? 1 : 0.65,
                };
                if (item.Reminded) time.Foreground = RemindedBrush;
                DockPanel.SetDock(time, System.Windows.Controls.Dock.Right);
                row.Children.Add(time);
            }
        }
        var text = new TextBlock
        {
            Text = item.Text, ToolTip = item.Text, TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0),
        };
        if (item.Done)
        {
            text.TextDecorations = TextDecorations.Strikethrough;
            text.Opacity = 0.5;
        }
        var area = new Border { Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = text };
        area.MouseLeftButtonUp += (_, e) => { _notes!.Toggle(item); e.Handled = true; };
        row.Children.Add(area);
        return row;
    }

    void Choose(NoteItem? item)
    {
        _choosing = item;
        _stale = true;
        Rebuild();
    }

    /// <summary>Notun satırında hazır hatırlatma saatleri.</summary>
    FrameworkElement Choices(NoteItem item)
    {
        var row = new DockPanel { Height = 28, LastChildFill = false };
        var now = DateTime.Now;
        row.Children.Add(Icon("\uE72B", Lang.T("Geri"), 1, System.Windows.Controls.Dock.Left, () => Choose(null)));
        Add(Lang.T("10 dk"), 56, () => DateTime.Now.AddMinutes(10));
        Add(Lang.T("1 saat"), 60, () => DateTime.Now.AddHours(1));
        if (now.Hour < 20) Add("20:00", 56, () => now.Date.AddHours(20));
        Add(Lang.T("Yarın") + " 09:00", Lang.English ? 108 : 88, () => now.Date.AddDays(1).AddHours(9));
        if (item.RemindAt != null) Add(Lang.T("Kaldır"), 60, () => null);
        return row;

        void Add(string text, double width, Func<DateTime?> at)
        {
            var button = new Button { Style = (Style)FindResource("PanelButton"), Content = text, Width = width, FontSize = 12, Margin = new Thickness(2) };
            DockPanel.SetDock(button, System.Windows.Controls.Dock.Left);
            button.Click += (_, _) =>
            {
                _choosing = null;
                _notes!.SetReminder(item, at()?.ToUniversalTime());
            };
            row.Children.Add(button);
        }
    }

    Button Icon(string glyph, string tip, double opacity, System.Windows.Controls.Dock side, Action click)
    {
        var button = new Button
        {
            Style = (Style)FindResource("SmallIconButton"), FontFamily = (FontFamily)FindResource("IconFont"),
            Content = glyph, FontSize = 12, ToolTip = tip, Opacity = opacity,
        };
        DockPanel.SetDock(button, side);
        button.Click += (_, _) => click();
        return button;
    }

    void ClearDone_Click(object sender, RoutedEventArgs e) => _notes?.ClearDone();

    // Liste sığmıyorsa tekerlek listeyi kaydırır, sığıyorsa sayfayı değiştirir.
    void Scroll_Wheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        if (Scroll.ScrollableHeight > 0) Scroll.ScrollToVerticalOffset(Scroll.VerticalOffset - e.Delta / 2.0);
        else RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
    }
}
