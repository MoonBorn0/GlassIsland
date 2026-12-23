using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using GlassIsland.Core;
using Button = System.Windows.Controls.Button;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using TextBox = System.Windows.Controls.TextBox;

namespace GlassIsland.App.Side;

/// <summary>Seçilen klasörlerdeki projeler: git durumu, son commitler ve projeyi açan düğmeler.</summary>
internal sealed class ProjectsTab : System.Windows.Controls.UserControl, ISideTab
{
    static readonly TimeSpan Fresh = TimeSpan.FromSeconds(20);

    readonly SideContext _context;
    readonly Grid _layout = new();
    readonly DockPanel _list = new();
    readonly StackPanel _rows = new(), _roots = new(), _detail = new();
    readonly ScrollViewer _detailScroll;
    readonly TextBox _filter;
    readonly Dictionary<string, GitStatus?> _status = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, Border> _rowOf = new(StringComparer.OrdinalIgnoreCase);
    IReadOnlyList<ProjectEntry> _projects = [];
    ProjectEntry? _selected;
    DateTime _refreshed;
    int _refresh, _load;
    bool _wide;

    public ProjectsTab(SideContext context)
    {
        _context = context;
        var search = SideUi.Input(Lang.T("Projelerde ara"), _ => { if (Visible().FirstOrDefault() is { } first) Select(first); return false; }, out _filter);
        search.Margin = new Thickness(0);
        _filter.TextChanged += (_, _) => ShowRows();
        var refresh = SideUi.IconButton("\uE72C", Lang.T("Yenile"), Refresh);
        refresh.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(refresh, System.Windows.Controls.Dock.Right);
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        top.Children.Add(refresh);
        top.Children.Add(search);
        DockPanel.SetDock(top, System.Windows.Controls.Dock.Top);
        _list.Children.Add(top);
        var body = new StackPanel();
        body.Children.Add(_rows);
        body.Children.Add(_roots);
        _list.Children.Add(SideUi.Scroll(body));
        _detailScroll = SideUi.Scroll(_detail);
        _layout.ColumnDefinitions.Add(new ColumnDefinition());
        _layout.ColumnDefinitions.Add(new ColumnDefinition());
        _layout.Children.Add(_list);
        _layout.Children.Add(_detailScroll);
        Content = _layout;
        ShowRoots();
        ShowRows();
        Arrange();
    }

    public void Shown()
    {
        if (DateTime.UtcNow - _refreshed > Fresh) Refresh();
    }

    public void Hidden() { }

    public void SetWide(bool wide)
    {
        _wide = wide;
        if (wide && _selected == null && Visible().FirstOrDefault() is { } first) Select(first);
        else ShowDetailHeader();
        Arrange();
    }

    public bool Back()
    {
        if (_wide || _selected == null) return false;
        Select(null);
        return true;
    }

    /// <summary>Genişte liste ve ayrıntı yan yana, darda ayrıntı listenin yerine geçer.</summary>
    void Arrange()
    {
        _layout.ColumnDefinitions[0].Width = _wide ? new GridLength(330) : new GridLength(1, GridUnitType.Star);
        _layout.ColumnDefinitions[1].Width = _wide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Grid.SetColumn(_detailScroll, _wide ? 1 : 0);
        _detailScroll.Margin = new Thickness(_wide ? 20 : 0, 0, 0, 0);
        _list.Visibility = _wide || _selected == null ? Visibility.Visible : Visibility.Collapsed;
        _detailScroll.Visibility = _selected != null ? Visibility.Visible : Visibility.Collapsed;
    }

    IEnumerable<ProjectEntry> Visible()
    {
        var text = _filter.Text.Trim();
        return _projects.Where(p => text.Length == 0 || Lang.Culture.CompareInfo.IndexOf(p.Name, text, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0);
    }

    async void Refresh()
    {
        int ticket = ++_refresh;
        _refreshed = DateTime.UtcNow;
        var roots = _context.Store.Data.ProjectRoots.ToArray();
        var projects = await Task.Run(() => ProjectReader.Read(roots));
        if (ticket != _refresh) return;
        _projects = projects;
        if (_selected != null && projects.All(p => p.Path != _selected.Path)) Select(null);
        ShowRows();
        if (_selected != null) Load(_selected);
        else if (_wide && Visible().FirstOrDefault() is { } first) Select(first);
        await Task.WhenAll(projects.Where(p => p.IsGit).Select(async p =>
        {
            var output = await ProjectReader.GitAsync(p.Path, "status", "--porcelain=v2", "--branch");
            if (ticket != _refresh) return;
            _status[p.Path] = output == null ? null : GitInfo.ParseStatus(output);
            ShowRow(p);
        }));
    }

    void ShowRows()
    {
        _rows.Children.Clear();
        _rowOf.Clear();
        foreach (var project in Visible())
        {
            var row = Row(project);
            _rowOf[project.Path] = row;
            _rows.Children.Add(row);
        }
        if (_rows.Children.Count > 0 || _context.Store.Data.ProjectRoots.Count == 0) return;
        _rows.Children.Add(SideUi.Hint(_projects.Count > 0 ? Lang.T("Sonuç bulunamadı") : _refreshed == default ? Lang.T("Yükleniyor…") : Lang.T("Bu klasörlerde proje bulunamadı")));
    }

    void ShowRow(ProjectEntry project)
    {
        if (!_rowOf.TryGetValue(project.Path, out var old)) return;
        int index = _rows.Children.IndexOf(old);
        var row = _rowOf[project.Path] = Row(project);
        bool focused = old.IsKeyboardFocused;
        _rows.Children.RemoveAt(index);
        _rows.Children.Insert(index, row);
        if (focused) row.Focus();
    }

    Border Row(ProjectEntry project)
    {
        string subtitle = Lang.T("git yok");
        bool changed = false;
        if (project.IsGit)
        {
            if (!_status.TryGetValue(project.Path, out var status)) subtitle = "…";
            else if (status == null) subtitle = Lang.T("Git durumu okunamadı");
            else
            {
                changed = status.Changed > 0;
                subtitle = status.Branch + " · " + (changed ? Lang.F("{0} değişiklik", status.Changed) : Lang.T("temiz"));
                if (status.Ahead > 0) subtitle += " ↑" + status.Ahead;
                if (status.Behind > 0) subtitle += " ↓" + status.Behind;
            }
        }
        var right = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(8, 0, 0, 0) };
        // Kaydedilmemiş değişiklik: yazıya ek olarak uzaktan seçilen bir nokta.
        if (changed) right.Children.Add(new System.Windows.Shapes.Ellipse
        {
            Width = 7, Height = 7, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center,
            Fill = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF0, 0xA0, 0x30)),
        });
        right.Children.Add(SideUi.Text(GitInfo.RelativeTime(project.ActivityUtc, DateTime.UtcNow), 11.5, 0.65));
        var row = SideUi.Row(project.Name, subtitle, null, right, () => Select(project));
        row.ToolTip = project.Path;
        SideUi.Select(row, _selected?.Path == project.Path);
        return row;
    }

    void ShowRoots()
    {
        _roots.Children.Clear();
        var roots = _context.Store.Data.ProjectRoots;
        var add = SideUi.Button(Lang.T("Proje klasörü ekle"), AddRoot, "\uE710");
        add.HorizontalAlignment = HorizontalAlignment.Left;
        if (roots.Count == 0)
        {
            var empty = new StackPanel();
            empty.Children.Add(SideUi.Hint(Lang.T("Projelerinin içinde durduğu klasörü seç. Alt klasörlerin her biri bir proje olarak listelenir.")));
            empty.Children.Add(add);
            _roots.Children.Add(SideUi.Card(empty));
            return;
        }
        _roots.Children.Add(SideUi.Heading(Lang.T("Proje klasörleri")));
        foreach (var root in roots.ToArray())
            _roots.Children.Add(SideUi.Row(root, null, SideUi.Glyph("\uE8B7", 16), SideUi.IconButton("\uE711", Lang.T("Listeden kaldır"), () => ChangeRoots(r => r.Remove(root))), null));
        _roots.Children.Add(add);
    }

    void AddRoot()
    {
        if (_context.PickFolder(Lang.T("Proje klasörü ekle")) is not { } path) return;
        if (!_context.Store.Data.ProjectRoots.Contains(path, StringComparer.OrdinalIgnoreCase)) ChangeRoots(r => r.Add(path));
    }

    void ChangeRoots(Action<List<string>> change)
    {
        _context.Store.Update(d => change(d.ProjectRoots));
        ShowRoots();
        Refresh();
    }

    void Select(ProjectEntry? project)
    {
        _selected = project;
        foreach (var (path, row) in _rowOf) SideUi.Select(row, path == project?.Path);
        ShowDetailHeader();
        Arrange();
        if (project != null)
        {
            _detailScroll.ScrollToTop();
            Load(project);
        }
    }

    readonly StackPanel _history = new();
    readonly TextBlock _error = SideUi.Hint("");

    void ShowDetailHeader()
    {
        _detail.Children.Clear();
        if (_selected is not { } project) return;
        if (!_wide)
        {
            var back = SideUi.Button(Lang.T("Projelere dön"), () => Back(), "\uE72B");
            back.HorizontalAlignment = HorizontalAlignment.Left;
            back.Margin = new Thickness(0, 0, 0, 12);
            _detail.Children.Add(back);
        }
        var name = SideUi.Text(project.Name, 19, bold: true);
        name.Margin = new Thickness(8, 2, 8, 2);
        _detail.Children.Add(name);
        var path = SideUi.Text(project.Path, 11.5, 0.65);
        path.Margin = new Thickness(8, 0, 8, 10);
        path.ToolTip = project.Path;
        _detail.Children.Add(path);
        var actions = new WrapPanel();
        actions.Children.Add(SideUi.Button(Lang.T("Klasör"), () => OpenFolder(project.Path), "\uE8B7"));
        if (ProjectReader.Code is { } code) actions.Children.Add(SideUi.Button("VS Code", () => Start(code, null, project.Path), "\uE943"));
        actions.Children.Add(SideUi.Button("Terminal", () => OpenTerminal(project.Path), "\uE756"));
        if (ProjectReader.HasClaude) actions.Children.Add(SideUi.Button(Lang.T("Claude'u burada aç"), () => OpenTerminal(project.Path, "cmd.exe", "/k", "claude"), "\uE99A"));
        _detail.Children.Add(actions);
        _error.Visibility = Visibility.Collapsed;
        _detail.Children.Add(_error);
        _detail.Children.Add(_history);
    }

    string? _loaded;

    async void Load(ProjectEntry project)
    {
        int ticket = ++_load;
        // Aynı proje tazelenirken eski liste yerinde kalsın, başka projeninki kalmasın.
        if (_loaded != project.Path) _history.Children.Clear();
        _loaded = project.Path;
        if (!project.IsGit) return;
        var log = ProjectReader.GitAsync(project.Path, "log", "-8", "--no-show-signature", "--format=%h%x09%ct%x09%s");
        var trees = ProjectReader.GitAsync(project.Path, "worktree", "list", "--porcelain");
        await Task.WhenAll(log, trees);
        if (ticket != _load) return;
        _history.Children.Clear();
        _history.Children.Add(SideUi.Heading(Lang.T("Son commitler")));
        var commits = GitInfo.ParseCommits(log.Result ?? "");
        foreach (var commit in commits)
        {
            var row = SideUi.Row(commit.Title, GitInfo.RelativeTime(commit.TimeUtc, DateTime.UtcNow) + " · " + commit.Hash, null, null, null);
            row.ToolTip = commit.Title;
            _history.Children.Add(row);
        }
        if (commits.Count == 0) _history.Children.Add(SideUi.Hint(Lang.T("Henüz commit yok")));
        var copies = GitInfo.ParseWorktrees(trees.Result ?? "");
        if (copies.Count == 0) return;
        _history.Children.Add(SideUi.Heading(Lang.T("Çalışma kopyaları")));
        foreach (var copy in copies)
        {
            var folder = copy.Path.Replace('/', '\\');
            var row = SideUi.Row(Path.GetFileName(folder), copy.Branch, SideUi.Glyph("\uE8B7", 16), null, () => OpenFolder(folder));
            row.ToolTip = folder;
            _history.Children.Add(row);
        }
    }

    void OpenFolder(string path) => Start("explorer.exe", null, path);

    /// <summary>Windows Terminal'de, yoksa PowerShell ya da verilen komutun kendi penceresinde açar.</summary>
    void OpenTerminal(string folder, params string[] command)
    {
        // wt noktalı virgülü yeni sekme komutu sayar.
        if (ProjectReader.Terminal is { } terminal) Start(terminal, null, ["-d", folder.Replace(";", "\\;"), .. command]);
        else if (command.Length > 0) Start(command[0], folder, command[1..]);
        else Start("powershell.exe", folder);
    }

    void Start(string file, string? folder, params string[] arguments)
    {
        var start = new ProcessStartInfo(file) { UseShellExecute = false, WorkingDirectory = folder ?? "" };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        try { Process.Start(start)?.Dispose(); }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException)
        {
            _error.Text = Lang.T("Açılamadı");
            _error.Visibility = Visibility.Visible;
            return;
        }
        _context.Close();
    }
}
