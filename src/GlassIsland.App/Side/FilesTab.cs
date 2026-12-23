using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GlassIsland.App.Launcher;
using GlassIsland.App.Notch;
using GlassIsland.Core;
using Image = System.Windows.Controls.Image;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace GlassIsland.App.Side;

/// <summary>Favori klasörler, dosya rafı ve son dosyalar. Tek tıklama önizler, çift tıklama açar, satırlar dışarı sürüklenir.</summary>
internal sealed class FilesTab : System.Windows.Controls.UserControl, ISideTab
{
    readonly SideContext _context;
    readonly Grid _layout = new();
    readonly StackPanel _folders = new(), _shelf = new(), _recent = new();
    readonly ScrollViewer _list;
    readonly DockPanel _detail = new();
    readonly FrameworkElement _back;
    readonly TextBlock _hint;
    readonly FilePreview _preview;
    readonly List<(string Path, Border Row, bool Shelf)> _files = new();
    IReadOnlyList<string> _paths = [];
    bool _wide, _shown;
    int _refresh;
    string? _selected;

    public FilesTab(SideContext context)
    {
        _context = context;
        Focusable = true;
        FocusVisualStyle = null;
        _preview = new FilePreview(context.Close);
        _back = SideUi.Button(Lang.T("Listeye dön"), () => Back(), "\uE72B");
        _back.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        _back.Margin = new Thickness(0, 0, 0, 8);
        DockPanel.SetDock(_back, System.Windows.Controls.Dock.Top);
        _detail.Children.Add(_back);
        _detail.Children.Add(_preview);
        _hint = SideUi.Hint(Lang.T("Önizlemek için bir dosya seç"));
        _hint.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
        var sections = new StackPanel();
        sections.Children.Add(_folders);
        sections.Children.Add(_shelf);
        sections.Children.Add(SideUi.Heading(Lang.T("Son dosyalar")));
        sections.Children.Add(_recent);
        _list = SideUi.Scroll(sections);
        _layout.ColumnDefinitions.Add(new ColumnDefinition());
        _layout.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(_hint, 1);
        foreach (UIElement part in new UIElement[] { _list, _hint, _detail }) _layout.Children.Add(part);
        Content = _layout;
        PreviewKeyDown += Keys;
        context.Store.Changed += ShowFolders;
        context.Shelf.Changed += ShowShelf;
        ShowFolders();
        ShowShelf();
        Arrange();
    }

    public void Shown()
    {
        _shown = true;
        Focus();
        RefreshRecent();
    }

    public void Hidden() => _shown = false;

    public void SetWide(bool wide)
    {
        _wide = wide;
        Arrange();
    }

    public bool Back()
    {
        if (_selected == null) return false;
        var row = _files.Find(f => f.Path == _selected).Row;
        _selected = null;
        _preview.Clear();
        Mark();
        Arrange();
        if (row != null) row.Focus(); else Focus();
        return true;
    }

    /// <summary>Genişte liste ve önizleme yan yana, darda biri diğerinin yerine geçer.</summary>
    void Arrange()
    {
        bool open = _selected != null;
        _layout.ColumnDefinitions[0].Width = _wide ? new GridLength(330) : new GridLength(1, GridUnitType.Star);
        _layout.ColumnDefinitions[1].Width = _wide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Grid.SetColumn(_detail, _wide ? 1 : 0);
        _detail.Margin = new Thickness(_wide ? 20 : 0, 0, 0, 0);
        _list.Visibility = _wide || !open ? Visibility.Visible : Visibility.Collapsed;
        _detail.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        _hint.Visibility = _wide && !open ? Visibility.Visible : Visibility.Collapsed;
        _back.Visibility = _wide ? Visibility.Collapsed : Visibility.Visible;
    }

    void ShowFolders()
    {
        _folders.Children.Clear();
        _folders.Children.Add(SideUi.Heading(Lang.T("Favori klasörler")));
        var saved = _context.Store.Data.FavoriteFolders;
        foreach (var path in saved.Count > 0 ? saved.ToArray() : DefaultFolders())
        {
            var remove = saved.Count == 0 ? null : SideUi.IconButton("\uE711", Lang.T("Listeden kaldır"),
                () => _context.Store.Update(d => d.FavoriteFolders.Remove(path)));
            _folders.Children.Add(SideUi.Row(NameOf(path), path, SideUi.Glyph("\uE8B7", 18), remove, () => OpenFolder(path)));
        }
        var add = SideUi.Button(Lang.T("Klasör ekle"), AddFolder, "\uE710");
        add.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        _folders.Children.Add(add);
    }

    void AddFolder()
    {
        if (_context.PickFolder(Lang.T("Klasör ekle")) is not { } path) return;
        if (!_context.Store.Data.FavoriteFolders.Contains(path, StringComparer.OrdinalIgnoreCase))
            _context.Store.Update(d => d.FavoriteFolders.Add(path));
    }

    void ShowShelf()
    {
        _shelf.Children.Clear();
        _files.RemoveAll(f => f.Shelf);
        if (_context.Shelf.Paths.Count == 0) return;
        _shelf.Children.Add(SideUi.Heading(Lang.T("Dosya rafı")));
        var rows = _context.Shelf.Paths.Select(p => (p, FileRow(p, shelf: true), true)).ToArray();
        foreach (var (_, row, _) in rows) _shelf.Children.Add(row);
        _files.InsertRange(0, rows);
        Mark();
    }

    async void RefreshRecent()
    {
        int ticket = ++_refresh;
        var paths = await Task.Run(() => RecentFiles.Load(25));
        if (ticket != _refresh || !_shown) return;
        if (paths.SequenceEqual(_paths) && _recent.Children.Count > 0) return;
        _paths = paths;
        _recent.Children.Clear();
        _files.RemoveAll(f => !f.Shelf);
        foreach (var path in paths)
        {
            var row = FileRow(path, shelf: false);
            _files.Add((path, row, false));
            _recent.Children.Add(row);
        }
        if (paths.Count == 0) _recent.Children.Add(SideUi.Hint(Lang.T("Son açılan dosya yok")));
        Mark();
    }

    Border FileRow(string path, bool shelf)
    {
        var icon = new Image { Width = 24, Height = 24 };
        var remove = shelf ? SideUi.IconButton("\uE711", Lang.T("Raftan kaldır"), () => _context.Shelf.Remove(path)) : null;
        Border row = null!;
        row = SideUi.Row(NameOf(path), Path.GetDirectoryName(path), icon, remove, () => { row.Focus(); Select(path); });
        row.ToolTip = path;
        row.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) Open(path); };
        row.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || e.OriginalSource != row) return;
            e.Handled = true;
            Open(path);
        };
        ShelfPage.MakeDraggable(row, () => shelf ? _context.Shelf.DragSet(path) : new[] { path });
        LoadIcon();
        return row;

        async void LoadIcon() => icon.Source = await Task.Run(() => ShellIcon.Load(path));
    }

    void Select(string path)
    {
        _selected = path;
        Mark();
        Arrange();
        _ = _preview.Load(path);
    }

    void Mark()
    {
        foreach (var (path, row, _) in _files) SideUi.Select(row, path == _selected);
    }

    void Keys(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is System.Windows.Controls.Primitives.ButtonBase or System.Windows.Controls.Primitives.TextBoxBase) return;
        int focused = _files.FindIndex(f => f.Row.IsKeyboardFocused);
        if (e.Key == Key.Space)
        {
            int index = _files.FindIndex(f => f.Row.IsMouseOver);
            if (index < 0) index = focused;
            if (index < 0 && _selected == null) return;
            if (index < 0 || _files[index].Path == _selected) Back();
            else Select(_files[index].Path);
        }
        else if (e.Key is Key.Up or Key.Down && _files.Count > 0 && _list.IsVisible)
        {
            var next = _files[focused < 0 ? 0 : Math.Clamp(focused + (e.Key == Key.Down ? 1 : -1), 0, _files.Count - 1)];
            next.Row.Focus();
            next.Row.BringIntoView();
            if (_wide && _selected != null) Select(next.Path);
        }
        else return;
        e.Handled = true;
    }

    void Open(string path)
    {
        if (FilePreview.Start(path)) _context.Close();
    }

    void OpenFolder(string path)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { path } })?.Dispose(); }
        catch (Win32Exception) { return; }
        _context.Close();
    }

    static string NameOf(string path) => Path.GetFileName(path.TrimEnd('\\')) is { Length: > 0 } name ? name : path;

    static string[] DefaultFolders() => new[]
    {
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Services.DownloadService.Folder(),
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
    }.OfType<string>().Where(p => p.Length > 0).ToArray();
}
