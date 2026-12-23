using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GlassIsland.Core;
using Button = System.Windows.Controls.Button;
using Cursors = System.Windows.Input.Cursors;
using FontFamily = System.Windows.Media.FontFamily;
using UserControl = System.Windows.Controls.UserControl;

namespace GlassIsland.App.Notch;

/// <summary>Pano geçmişi: tıklanan metin yeniden panoya kopyalanır.</summary>
internal partial class ClipboardPage : UserControl, INotchPage
{
    static string Hint => Lang.T("Kopyalamak için tıkla");
    ClipboardHistory? _history;
    bool _active, _stale = true;

    public ClipboardPage()
    {
        InitializeComponent();
        Lang.Changed += () =>
        {
            HintText.Text = Hint;
            _stale = true;
            Rebuild();
        };
    }

    public ClipboardHistory History
    {
        set
        {
            _history = value;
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
            HintText.Text = Hint;
            Rebuild();
        }
    }

    void Rebuild()
    {
        if (!_active || !_stale || _history == null) return;
        _stale = false;
        Rows.Children.Clear();
        foreach (var item in _history.Items) Rows.Children.Add(Row(item));
        bool any = _history.Items.Count > 0;
        Empty.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        Bar.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
    }

    FrameworkElement Row(ClipboardItem item)
    {
        var row = new DockPanel { Height = 28 };
        row.Children.Add(Icon("\uE711", Lang.T("Sil"), 0.6, () => _history!.Remove(item)));
        row.Children.Add(Icon(item.Pinned ? "\uE77A" : "\uE718", item.Pinned ? Lang.T("Sabitlemeyi kaldır") : Lang.T("Sabitle"), item.Pinned ? 1 : 0.6,
            () => _history!.TogglePin(item)));
        var text = new TextBlock
        {
            Text = ClipboardHistory.Preview(item.Text), TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0),
        };
        var copy = new Border { Background = System.Windows.Media.Brushes.Transparent, Cursor = Cursors.Hand, Child = text };
        copy.MouseLeftButtonUp += (_, e) => { Copy(item); e.Handled = true; };
        row.Children.Add(copy);
        return row;
    }

    Button Icon(string glyph, string tip, double opacity, Action click)
    {
        var button = new Button
        {
            Style = (Style)FindResource("SmallIconButton"), FontFamily = (FontFamily)FindResource("IconFont"),
            Content = glyph, FontSize = 12, ToolTip = tip, Opacity = opacity,
        };
        DockPanel.SetDock(button, System.Windows.Controls.Dock.Right);
        button.Click += (_, _) => click();
        return button;
    }

    void Copy(ClipboardItem item)
    {
        try
        {
            System.Windows.Clipboard.SetDataObject(item.Text, true);
            HintText.Text = Lang.T("Kopyalandı");
        }
        catch (COMException) { HintText.Text = Lang.T("Pano meşgul, yeniden dene"); }
    }

    void Clear_Click(object sender, RoutedEventArgs e) => _history?.Clear();

    // Liste sığmıyorsa tekerlek listeyi kaydırır, sığıyorsa sayfayı değiştirir.
    void Scroll_Wheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        if (Scroll.ScrollableHeight > 0) Scroll.ScrollToVerticalOffset(Scroll.VerticalOffset - e.Delta / 2.0);
        else RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
    }
}
