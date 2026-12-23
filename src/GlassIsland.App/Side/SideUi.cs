using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using GlassIsland.App.Services;
using GlassIsland.Core;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using FontFamily = System.Windows.Media.FontFamily;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using TextBox = System.Windows.Controls.TextBox;

namespace GlassIsland.App.Side;

/// <summary>Kenar çubuğunun bir sekmesi (UserControl). İlk seçilişte kurulur, panel gizlenince yaşamayı sürdürür.</summary>
internal interface ISideTab
{
    /// <summary>Sekme göründü (panel yeniden açıldığında da): eskiyen bilgiler tazelensin.</summary>
    void Shown();
    /// <summary>Panel ya da sekme gizlendi: zamanlayıcı ve oynatma dursun.</summary>
    void Hidden();
    /// <summary>true: ~920 px geniş görünüm (liste ve ayrıntı yan yana); false: ~400 px dar görünüm.</summary>
    void SetWide(bool wide);
    /// <summary>Esc: sekme içinde kapatılacak bir şey varsa kapatıp true döner; yoksa panel kapanır.</summary>
    bool Back();
}

/// <summary>Sekmelerin ihtiyaç duyduğu ortak şeyler.</summary>
/// <param name="Close">Paneli kapatır (bir uygulama ya da klasör açılınca çağrılır).</param>
/// <param name="PickFolder">Klasör seçme penceresi (başlık verilir); açıkken panel kapanmaz. Vazgeçilirse null.</param>
/// <param name="PickFile">Aynısı dosya için (başlık, "Ad|*.uzantı").</param>
internal sealed record SideContext(SideStore Store, FileShelf Shelf, NoteList Notes, CalendarService Calendar,
    Action Close, Func<string, string?> PickFolder, Func<string, string, string?> PickFile);

/// <summary>Sekmelerin ortak görünümü. Yazı rengi pencereden miras alınır, zeminler yarı saydam gridir: koyu ve açık camda çalışır.</summary>
internal static class SideUi
{
    static object Resource(string key) => System.Windows.Application.Current.FindResource(key);

    public static TextBlock Text(string text, double size = 13, double opacity = 1, bool bold = false) => new()
    {
        Text = text, FontSize = size, Opacity = opacity, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>Bölüm başlığı.</summary>
    public static TextBlock Heading(string text)
    {
        var block = Text(text, 12, 0.7, bold: true);
        block.Margin = new Thickness(8, 14, 8, 6);
        return block;
    }

    /// <summary>Birden çok satıra yayılan soluk açıklama (boş liste, hata).</summary>
    public static TextBlock Hint(string text)
    {
        var block = Text(text, 12.5, 0.7);
        block.TextWrapping = TextWrapping.Wrap;
        block.TextTrimming = TextTrimming.None;
        block.Margin = new Thickness(8, 4, 8, 8);
        return block;
    }

    public static TextBlock Glyph(string glyph, double size = 15) => new()
    {
        Text = glyph, FontFamily = (FontFamily)Resource("IconFont"), FontSize = size,
        VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
    };

    /// <summary>Yazılı düğme, istenirse solunda simge.</summary>
    public static Button Button(string text, Action click, string? glyph = null)
    {
        var content = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(12, 0, 12, 0) };
        if (glyph != null)
        {
            var icon = Glyph(glyph, 13);
            icon.Margin = new Thickness(0, 0, 7, 0);
            content.Children.Add(icon);
        }
        content.Children.Add(Text(text, 12.5));
        var button = new Button { Style = (Style)Resource("PanelButton"), Height = 32, Focusable = true, Content = content };
        AutomationProperties.SetName(button, text);
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>Yalnızca simgeden oluşan küçük düğme; adı ipucunda ve ekran okuyucuda.</summary>
    public static Button IconButton(string glyph, string name, Action click)
    {
        var button = new Button
        {
            Style = (Style)Resource("SmallIconButton"), FontFamily = (FontFamily)Resource("IconFont"), Content = glyph,
            FontSize = 12, Width = 28, Height = 28, Focusable = true, ToolTip = name,
        };
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>Yuvarlak köşeli zemin.</summary>
    public static Border Card(UIElement child) => new()
    {
        CornerRadius = new CornerRadius(14), Background = Brush(0x1E), Padding = new Thickness(14, 12, 14, 12),
        Margin = new Thickness(0, 0, 0, 8), Child = child,
    };

    /// <summary>
    /// Liste satırı: solda simge, ortada başlık ve soluk alt yazı, sağda ek öğe. Tıklama ve Enter <paramref name="click"/> çağırır.
    /// Sağdaki düğmelerin tıklaması satırı tetiklemez.
    /// </summary>
    public static Border Row(string title, string? subtitle, UIElement? icon, UIElement? right, Action? click)
    {
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(Text(title));
        if (!string.IsNullOrEmpty(subtitle)) texts.Children.Add(Text(subtitle, 11.5, 0.65));
        var content = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
        if (icon != null)
        {
            var holder = new Border { Width = 28, Margin = new Thickness(0, 0, 10, 0), Child = icon };
            DockPanel.SetDock(holder, System.Windows.Controls.Dock.Left);
            content.Children.Add(holder);
        }
        if (right != null)
        {
            DockPanel.SetDock(right, System.Windows.Controls.Dock.Right);
            content.Children.Add(right);
        }
        content.Children.Add(texts);
        var row = new Border
        {
            CornerRadius = new CornerRadius(10), Background = Brushes.Transparent, Padding = new Thickness(8, 6, 8, 6),
            MinHeight = 40, Child = content, Focusable = click != null, FocusVisualStyle = null,
        };
        AutomationProperties.SetName(row, title);
        if (click == null) return row;
        row.Cursor = System.Windows.Input.Cursors.Hand;
        void Paint() => row.Background = row.Tag is true ? Brush(0x3C) : row.IsMouseOver || row.IsKeyboardFocused ? Brush(0x22) : Brushes.Transparent;
        row.MouseEnter += (_, _) => Paint();
        row.MouseLeave += (_, _) => Paint();
        row.GotKeyboardFocus += (_, _) => Paint();
        row.LostKeyboardFocus += (_, _) => Paint();
        row.MouseLeftButtonUp += (_, e) => { e.Handled = true; click(); };
        row.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || e.OriginalSource != row) return;
            e.Handled = true;
            click();
        };
        return row;
    }

    /// <summary>Satırı seçili gösterir.</summary>
    public static void Select(Border row, bool selected)
    {
        row.Tag = selected;
        row.Background = selected ? Brush(0x3C) : Brushes.Transparent;
    }

    /// <summary>Boşken ipucu gösteren tek satırlık kutu. Enter'da <paramref name="submit"/> çağrılır; true dönerse kutu boşalır.</summary>
    public static Border Input(string hint, Func<string, bool>? submit, out TextBox box)
    {
        var input = new TextBox { BorderThickness = new Thickness(0), Background = Brushes.Transparent, FontSize = 13, Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
        input.SetBinding(System.Windows.Controls.Control.ForegroundProperty, WindowForeground());
        input.SetBinding(TextBoxBase.CaretBrushProperty, WindowForeground());
        AutomationProperties.SetName(input, hint);
        var label = Text(hint, 13, 0.55);
        label.IsHitTestVisible = false;
        label.Margin = new Thickness(2, 0, 0, 0);
        input.TextChanged += (_, _) => label.Visibility = input.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
        if (submit != null) input.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            if (submit(input.Text)) input.Clear();
        };
        box = input;
        var grid = new Grid();
        grid.Children.Add(label);
        grid.Children.Add(input);
        return new Border { CornerRadius = new CornerRadius(11), Background = Brush(0x1E), Padding = new Thickness(12, 0, 12, 0), Height = 38, Margin = new Thickness(0, 0, 0, 8), Child = grid };
    }

    /// <summary>Dikey kaydırılan alan.</summary>
    public static ScrollViewer Scroll(UIElement content) => new()
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        Focusable = false, Content = content,
    };

    static System.Windows.Data.Binding WindowForeground() =>
        new("Foreground") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Window), 1) };

    static SolidColorBrush Brush(byte alpha)
    {
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(alpha, 0x80, 0x80, 0x80));
        brush.Freeze();
        return brush;
    }
}
