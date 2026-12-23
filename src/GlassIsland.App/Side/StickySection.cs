using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GlassIsland.Core;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;

namespace GlassIsland.App.Side;

/// <summary>Seçilen .md dosyalarının işaretsiz maddeleri sarı yapışkan not kartlarında; tıklanıp onaylanan madde dosyada işaretlenir.</summary>
internal sealed class StickySection : StackPanel
{
    const int Few = 3;
    static readonly SolidColorBrush Paper = Fill(0xFF, 0xF6, 0xB3), Top = Fill(0xF5, 0xDF, 0x7B), Ink = Fill(0x2B, 0x24, 0x10), Over = Fill(0xFA, 0xE9, 0x8A), Red = Fill(0x9C, 0x2B, 0x1A);

    readonly SideContext _context;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };
    readonly HashSet<string> _folded = new(StringComparer.OrdinalIgnoreCase), _expanded = new(StringComparer.OrdinalIgnoreCase);
    (string Path, string? Text)[] _files = [];
    (string Path, string Item)? _asking;
    string? _message;
    bool _busy, _built;

    internal StickySection(SideContext context)
    {
        _context = context;
        _timer.Tick += (_, _) => Refresh();
    }

    internal void Start()
    {
        _timer.Start();
        Refresh();
    }

    internal void Stop()
    {
        _timer.Stop();
        (_asking, _message) = (null, null);
        _built = false;
    }

    /// <summary>Esc: açık soruyu kapatır.</summary>
    internal bool Back()
    {
        if (_asking == null || _busy) return false;
        _asking = null;
        Build();
        return true;
    }

    /// <summary>Dosyaları okur; değişen varsa kartları yeniden çizer.</summary>
    internal async void Refresh()
    {
        var paths = _context.Store.Data.StickyNotes.ToArray();
        var files = await Task.Run(() => paths.Select(p => (p, Read(p))).ToArray());
        // Okurken liste değişti ya da işaretleme başladıysa sonraki tur gösterir.
        if (_busy || !paths.SequenceEqual(_context.Store.Data.StickyNotes)) return;
        if (_built && files.SequenceEqual(_files)) return;
        _files = files;
        Build();
    }

    static string? Read(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
    }

    void Build()
    {
        _built = true;
        Children.Clear();
        Children.Add(SideUi.Heading(Lang.T("Yapışkan notlar")));
        foreach (var (path, text) in _files) Children.Add(Card(path, text));
        if (_files.Length == 0) Children.Add(SideUi.Hint(Lang.T("Yapılacaklar yazan bir .md dosyası seç. İşaretsiz maddeleri (- [ ]) burada görünür.")));
        var add = SideUi.Button(Lang.T("Not dosyası ekle"), Add, "\uE710");
        add.HorizontalAlignment = HorizontalAlignment.Left;
        Children.Add(add);
    }

    void Add()
    {
        if (_context.PickFile(Lang.T("Not dosyası ekle"), Lang.T("Markdown notu") + "|*.md") is not { } path) return;
        if (_context.Store.Data.StickyNotes.Contains(path, StringComparer.OrdinalIgnoreCase)) return;
        _context.Store.Update(d => d.StickyNotes.Add(path));
        Refresh();
    }

    void Remove(string path)
    {
        _context.Store.Update(d => d.StickyNotes.Remove(path));
        _files = _files.Where(f => f.Path != path).ToArray();
        Build();
    }

    Border Card(string path, string? text)
    {
        var note = StickyNotes.Parse(text ?? "", Path.GetFileNameWithoutExtension(path));
        bool folded = _folded.Contains(path);
        var header = new DockPanel { Margin = new Thickness(12, 2, 4, 2) };
        var tools = new StackPanel { Orientation = Orientation.Horizontal };
        tools.Children.Add(Tool("\uE8A7", Lang.T("Dosyayı aç"), () => { if (FilePreview.Start(path)) _context.Close(); }));
        tools.Children.Add(Tool("\uE711", Lang.T("Listeden kaldır"), () => Remove(path)));
        tools.Children.Add(Tool(folded ? "\uE76C" : "\uE70D", folded ? Lang.T("Kartı aç") : Lang.T("Kartı katla"), () => Flip(_folded, path)));
        DockPanel.SetDock(tools, System.Windows.Controls.Dock.Right);
        header.Children.Add(tools);
        var title = SideUi.Text(note.Items.Count > 0 ? $"{note.Title} ({note.Items.Count})" : note.Title, 13, bold: true);
        title.ToolTip = path;
        header.Children.Add(title);

        var card = new StackPanel();
        card.Children.Add(new Border { Background = Top, CornerRadius = folded ? new CornerRadius(12) : new CornerRadius(12, 12, 0, 0), Child = header });
        if (!folded)
        {
            var body = new StackPanel { Margin = new Thickness(6, 6, 6, 8) };
            if (text == null) body.Children.Add(Line(Lang.T("Dosya okunamadı"), Red));
            else if (note.Items.Count + note.Steps.Count == 0) body.Children.Add(Line(Lang.T("Açık madde yok"), Ink));
            More(body, path, note.Items, item => Item(path, item));
            More(body, path + "\n", note.Steps, Step);
            card.Children.Add(body);
        }
        var border = new Border { Background = Paper, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 0, 8), Child = card };
        // Kart sarı kaldığı için yazı koyu ve açık camda aynı koyu renktir.
        System.Windows.Documents.TextElement.SetForeground(border, Ink);
        return border;
    }

    /// <summary>İlk üçü gösterir, kalanı okla açılır.</summary>
    void More<T>(StackPanel body, string key, IReadOnlyList<T> all, Func<T, UIElement> show)
    {
        bool open = _expanded.Contains(key);
        foreach (var one in open ? all : all.Take(Few)) body.Children.Add(show(one));
        if (all.Count <= Few) return;
        var more = SideUi.Button(open ? Lang.T("Daha az göster") : Lang.F("{0} tane daha", all.Count - Few), () => Flip(_expanded, key), open ? "\uE70E" : "\uE70D");
        more.Foreground = Ink;
        more.HorizontalAlignment = HorizontalAlignment.Left;
        body.Children.Add(more);
    }

    UIElement Item(string path, string item)
    {
        bool asking = _asking == (path, item);
        var box = SideUi.Glyph("\uE739", 14);
        box.VerticalAlignment = VerticalAlignment.Top;
        box.Margin = new Thickness(0, 2, 9, 0);
        DockPanel.SetDock(box, System.Windows.Controls.Dock.Left);
        var texts = new StackPanel();
        texts.Children.Add(Body(item, whole: asking));
        var content = new DockPanel();
        content.Children.Add(box);
        content.Children.Add(texts);
        var row = new Border
        {
            Background = asking ? Over : System.Windows.Media.Brushes.Transparent, CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 5, 7, 5),
            Child = content, Focusable = true, FocusVisualStyle = null, Cursor = System.Windows.Input.Cursors.Hand,
        };
        AutomationProperties.SetName(row, item);
        if (asking)
        {
            var ask = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            if (_message != null) ask.Children.Add(Line(_message, Red));
            var buttons = new WrapPanel();
            var yes = SideUi.Button(Lang.T("Tamamlandı"), () => Complete(path, item), "\uE73E");
            var no = SideUi.Button(Lang.T("Vazgeç"), () => Back());
            foreach (var button in new[] { yes, no })
            {
                button.Foreground = Ink;
                button.IsEnabled = !_busy;
                buttons.Children.Add(button);
            }
            ask.Children.Add(buttons);
            texts.Children.Add(ask);
            return row;
        }
        void Paint() => row.Background = row.IsMouseOver || row.IsKeyboardFocused ? Over : System.Windows.Media.Brushes.Transparent;
        row.MouseEnter += (_, _) => Paint();
        row.MouseLeave += (_, _) => Paint();
        row.GotKeyboardFocus += (_, _) => Paint();
        row.LostKeyboardFocus += (_, _) => Paint();
        row.MouseLeftButtonUp += (_, _) => Ask();
        row.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Space)) return;
            e.Handled = true;
            Ask();
        };
        return row;

        void Ask()
        {
            if (_busy) return;
            (_asking, _message) = ((path, item), null);
            Build();
        }
    }

    static UIElement Step(StickyStep step)
    {
        var texts = new StackPanel { Margin = new Thickness(7, 5, 7, 5), ToolTip = step.Text };
        texts.Children.Add(SideUi.Text(step.Topic, 12, 0.85, bold: true));
        var body = Body(step.Text, whole: false);
        body.Opacity = 0.8;
        texts.Children.Add(body);
        return texts;
    }

    async void Complete(string path, string item)
    {
        if (_busy) return;
        _busy = true;
        Build();
        var result = await StickyNotes.CompleteAsync(path, item);
        _busy = false;
        _message = result switch
        {
            StickyResult.Conflict => Lang.T("Not aynı anda değişti, yeniden dene."),
            StickyResult.Failed => Lang.T("İşaretlenemedi."),
            _ => null,
        };
        // Madde başka yerden işaretlenmişse de liste tazelenince düşer.
        if (_message == null) _asking = null;
        _built = false;
        Refresh();
    }

    void Flip(HashSet<string> set, string key)
    {
        if (!set.Remove(key)) set.Add(key);
        Build();
    }

    /// <summary>Uzun madde üç satırda kesilir; tıklanınca tamamı görünür.</summary>
    static TextBlock Body(string text, bool whole)
    {
        var block = SideUi.Text(text.Replace("**", "").Replace("`", ""), 12.5);
        block.TextWrapping = TextWrapping.Wrap;
        block.LineHeight = 17;
        if (!whole) block.MaxHeight = 3 * block.LineHeight;
        return block;
    }

    static TextBlock Line(string text, SolidColorBrush color)
    {
        var line = SideUi.Text(text, 12.5);
        line.TextWrapping = TextWrapping.Wrap;
        line.Foreground = color;
        line.Margin = new Thickness(7, 4, 7, 4);
        return line;
    }

    static Button Tool(string glyph, string name, Action click)
    {
        var button = SideUi.IconButton(glyph, name, click);
        button.Foreground = Ink;
        return button;
    }

    static SolidColorBrush Fill(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
