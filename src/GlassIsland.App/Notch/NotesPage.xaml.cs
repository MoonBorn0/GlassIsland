using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GlassIsland.Core;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using Cursors = System.Windows.Input.Cursors;
using FontFamily = System.Windows.Media.FontFamily;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using UserControl = System.Windows.Controls.UserControl;

namespace GlassIsland.App.Notch;

/// <summary>Notlar ve yapılacaklar. Tıklanan not yapıldı sayılır, yeniden tıklanınca geri açılır.</summary>
internal partial class NotesPage : UserControl
{
    NoteList? _notes;
    bool _active, _stale = true;

    /// <summary>Kutuya tıklandı: pencere klavye odağını alıp <see cref="BeginEdit"/> çağırmalı.</summary>
    public event Action? EditRequested;
    public event Action? EditEnded;

    public NotesPage() => InitializeComponent();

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
            Rebuild();
        }
    }

    public void BeginEdit() => Keyboard.Focus(Input);

    void Input_Down(object sender, MouseButtonEventArgs e) => EditRequested?.Invoke();

    void Input_Changed(object sender, TextChangedEventArgs e) =>
        Placeholder.Visibility = Input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

    // Esc yazıyı silmez; kutuya dönünce kaldığı yerden sürer.
    void Input_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) EditEnded?.Invoke();
        else if (e.Key == Key.Enter)
        {
            if (_notes?.Add(Input.Text) == true)
            {
                Input.Clear();
                Scroll.ScrollToTop();
            }
        }
        else return;
        e.Handled = true;
    }

    void Rebuild()
    {
        if (!_active || !_stale || _notes == null) return;
        _stale = false;
        Rows.Children.Clear();
        foreach (var item in _notes.Items) Rows.Children.Add(Row(item));
        int done = _notes.Items.Count - _notes.OpenCount;
        Empty.Visibility = _notes.Items.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
        Bar.Visibility = done > 0 ? Visibility.Visible : Visibility.Collapsed;
        CountText.Text = $"{_notes.OpenCount} açık, {done} bitti";
    }

    FrameworkElement Row(NoteItem item)
    {
        var row = new DockPanel { Height = 28 };
        row.Children.Add(Icon("\uE711", "Sil", 0.6, System.Windows.Controls.Dock.Right, () => _notes!.Remove(item)));
        row.Children.Add(Icon(item.Done ? "\uE73E" : "\uEA3A", item.Done ? "Yeniden aç" : "Yapıldı", 1, System.Windows.Controls.Dock.Left, () => _notes!.Toggle(item)));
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
