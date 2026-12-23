using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GlassIsland.App.Launcher;
using GlassIsland.Core;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using Cursors = System.Windows.Input.Cursors;
using DataFormats = System.Windows.DataFormats;
using DataObject = System.Windows.DataObject;
using DragDropEffects = System.Windows.DragDropEffects;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Image = System.Windows.Controls.Image;
using Point = System.Windows.Point;
using UserControl = System.Windows.Controls.UserControl;

namespace GlassIsland.App.Notch;

/// <summary>Dosya rafı: bırakılan dosyalar buradan başka uygulamalara sürüklenir. Tıklama seçer, çift tıklama dosyayı açar.</summary>
internal partial class ShelfPage : UserControl, INotchPage
{
    /// <summary>Raftan dışarı sürükleme sürüyor; ada kendi dosyalarını geri almasın.</summary>
    public static bool Dragging { get; private set; }

    FileShelf? _shelf;
    bool _active, _stale = true;

    public ShelfPage()
    {
        InitializeComponent();
        Lang.Changed += () => { _stale = true; Rebuild(); };
        MakeDraggable(DragAll, () => _shelf!.Selected is { Count: > 0 } selected ? selected : _shelf.Paths);
        Phone.FileReceived += path => _shelf?.Add(new[] { path });
        Phone.Closed += () => ShowPhone(false);
    }

    public FileShelf Shelf
    {
        set
        {
            _shelf = value;
            value.Changed += () => { _stale = true; Rebuild(); };
            value.SelectionChanged += ShowSelection;
        }
    }

    public bool Active
    {
        get => _active;
        set
        {
            if (_active == value) return;
            _active = value;
            // Dosyalar bu arada silinmiş ya da taşınmış olabilir.
            _stale |= value;
            Rebuild();
        }
    }

    void Rebuild()
    {
        if (!_active || !_stale || _shelf == null) return;
        _stale = false;
        Files.Children.Clear();
        foreach (var path in _shelf.Paths) Files.Children.Add(Tile(path));
        bool any = _shelf.Paths.Count > 0;
        Empty.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        DragAll.Visibility = ClearButton.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        ShowSelection();
    }

    /// <summary>Seçilenleri işaretler; seçim varken alttaki düğmeler yalnızca onlara uygulanır.</summary>
    void ShowSelection()
    {
        var selected = _shelf!.Selected;
        foreach (Grid tile in Files.Children)
            tile.Children[0].Visibility = selected.Contains((string)tile.Tag) ? Visibility.Visible : Visibility.Hidden;
        bool some = selected.Count > 0;
        CountText.Text = some ? Lang.F("{0} seçili", selected.Count) : _shelf.Paths.Count > 0 ? Lang.F("{0} öğe", _shelf.Paths.Count) : "";
        DragText.Text = some ? Lang.T("Seçilenleri sürükle") : Lang.T("Hepsini sürükle");
        ClearButton.Content = some ? Lang.T("Kaldır") : Lang.T("Temizle");
    }

    FrameworkElement Tile(string path)
    {
        var name = Path.GetFileName(path.TrimEnd('\\'));
        if (name.Length == 0) name = path;
        var icon = new Image { Width = 32, Height = 32, Margin = new Thickness(0, 10, 0, 4) };
        var label = new TextBlock { Text = name, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center };
        var stack = new StackPanel { Margin = new Thickness(4, 0, 4, 0) };
        stack.Children.Add(icon);
        stack.Children.Add(label);
        var remove = new Button
        {
            Style = (Style)FindResource("SmallIconButton"), Content = "\u2715", FontSize = 9, Width = 18, Height = 18, ToolTip = Lang.T("Raftan kaldır"),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Hidden,
        };
        remove.Click += (_, _) => _shelf!.Remove(path);
        var tile = new Grid { Width = 82, Margin = new Thickness(3), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = path, Tag = path };
        var mark = new Border { CornerRadius = new CornerRadius(12), Opacity = 0.45, Visibility = Visibility.Hidden };
        mark.SetResourceReference(Border.BackgroundProperty, "AccentFillBrush");
        tile.Children.Add(mark);
        tile.Children.Add(stack);
        tile.Children.Add(remove);
        tile.MouseEnter += (_, _) => remove.Visibility = Visibility.Visible;
        tile.MouseLeave += (_, _) => remove.Visibility = Visibility.Hidden;
        MakeDraggable(tile, () => _shelf!.DragSet(path), () => _shelf!.Toggle(path));
        tile.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) Open(path); };
        LoadIcon();
        return tile;

        // Ağ yolu yanıt vermeyebilir: disk ve simge arka planda.
        async void LoadIcon()
        {
            var (exists, source) = await Task.Run(() => Exists(path) ? (true, ShellIcon.Load(path)) : (false, null));
            icon.Source = source;
            if (exists) return;
            tile.Opacity = 0.4;
            tile.ToolTip = path + "\n" + Lang.T("Bulunamadı");
        }
    }

    static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    internal static void MakeDraggable(FrameworkElement element, Func<IReadOnlyList<string>> paths, Action? click = null)
    {
        Point? start = null;
        element.MouseLeftButtonDown += (_, e) => start = e.GetPosition(element);
        element.MouseLeftButtonUp += (_, _) =>
        {
            if (start == null) return;
            start = null;
            click?.Invoke();
        };
        element.MouseMove += (_, e) =>
        {
            if (start is not { } from) return;
            if (e.LeftButton != MouseButtonState.Pressed) { start = null; return; }
            var delta = e.GetPosition(element) - from;
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            start = null;
            var files = paths().Where(Exists).ToArray();
            if (files.Length == 0) return;
            Dragging = true;
            // Yalnızca kopya ve kısayol: bırakılan yer özgün dosyayı taşıyamasın.
            try { DragDrop.DoDragDrop(element, new DataObject(DataFormats.FileDrop, files), DragDropEffects.Copy | DragDropEffects.Link); }
            catch (System.Runtime.InteropServices.COMException) { }
            finally { Dragging = false; }
        };
    }

    static void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose(); }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or FileNotFoundException) { }
    }

    void Phone_Click(object sender, RoutedEventArgs e)
    {
        ShowPhone(true);
        Phone.Begin();
    }

    void ShowPhone(bool show)
    {
        Phone.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        Shelved.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Uygulama kapanırken yarım kalan dosyalar silinsin.</summary>
    public void StopReceiving() => Phone.End();

    void Clear_Click(object sender, RoutedEventArgs e)
    {
        if (_shelf?.Selected.Count > 0) _shelf.RemoveSelected();
        else _shelf?.Clear();
    }

    // Dosyalar sığmıyorsa tekerlek rafı kaydırır, sığıyorsa sayfayı değiştirir.
    void Scroll_Wheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        if (Scroll.ScrollableWidth > 0) Scroll.ScrollToHorizontalOffset(Scroll.HorizontalOffset - e.Delta);
        else RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
    }
}
