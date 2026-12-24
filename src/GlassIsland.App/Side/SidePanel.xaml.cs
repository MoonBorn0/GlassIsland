using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using GlassIsland.App.Native;
using GlassIsland.App.Services;
using GlassIsland.Core;
using Brushes = System.Windows.Media.Brushes;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using RadioButton = System.Windows.Controls.RadioButton;

namespace GlassIsland.App.Side;

/// <summary>Sol kenardan açılan panel. Kapanınca gizlenir; sekmelerin durumu bir sonraki açılışa kalır.</summary>
internal partial class SidePanel : Window
{
    const double Narrow = 400, Broad = 920, MaxHeightDip = 860, Gap = 24;
    readonly SideStore _store;
    readonly SideContext _context;
    readonly Dictionary<string, (RadioButton Button, Func<SideContext, ISideTab> Create)> _tabs = new();
    readonly Dictionary<string, ISideTab> _open = new();
    ISideTab? _current;
    double _broad = Broad;
    bool _leaving, _hold;

    internal bool Open => IsVisible && !_leaving;

    internal SidePanel(SideStore store, FileShelf shelf, NoteList notes, CalendarService calendar, AppSettings settings)
    {
        _store = store;
        InitializeComponent();
        if (settings.LightGlass)
        {
            Card.Background = Brushes.WhiteSmoke;
            Foreground = Brushes.Black;
            // Uygulamanın açık mavisi beyazda okunmuyor.
            Resources["AccentBrush"] = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x1F, 0x5F, 0xC4));
        }
        else
        {
            if (GlassPaint.Fill(settings, GlassPaint.SurfaceAlpha(settings)) is { } fill) Card.Background = fill;
            if (GlassPaint.Rim(settings) is { } rim) Card.BorderBrush = rim;
        }
        Card.Effect = ContentRoot.Effect = GlassPaint.TextShadow(settings);
        _context = new SideContext(store, shelf, notes, calendar, Leave, PickFolder, PickFile);
        if (settings.Shows(BarItems.Projects)) AddTab("projects", Lang.T("Projeler"), c => new ProjectsTab(c));
        if (settings.Shows(BarItems.Files)) AddTab("files", Lang.T("Dosyalar"), c => new FilesTab(c));
        if (settings.Shows(BarItems.Today)) AddTab("today", Lang.T("Bugün"), c => new TodayTab(c));
        Deactivated += (_, _) => { if (!_hold) Leave(); };
        UpdateWideButton();
    }

    void AddTab(string id, string name, Func<SideContext, ISideTab> create)
    {
        var button = new RadioButton { Style = (Style)Resources["TabButton"], Content = name, GroupName = "side" };
        AutomationProperties.SetName(button, name);
        button.Checked += (_, _) => Select(id);
        Tabs.Children.Add(button);
        _tabs.Add(id, (button, create));
    }

    void Select(string id)
    {
        _current?.Hidden();
        if (!_open.TryGetValue(id, out var tab))
        {
            _open[id] = tab = _tabs[id].Create(_context);
            Host.Children.Add((UIElement)tab);
        }
        foreach (var other in _open.Values) ((UIElement)other).Visibility = other == tab ? Visibility.Visible : Visibility.Collapsed;
        _current = tab;
        tab.SetWide(_store.Data.Wide);
        if (IsVisible) tab.Shown();
        if (_store.Data.Tab != id) _store.Update(d => d.Tab = id);
    }

    /// <summary>Paneli verilen ekranın sol kenarında açar.</summary>
    internal void Enter(System.Windows.Forms.Screen screen)
    {
        if (Open) return;
        _leaving = false;
        var handle = new WindowInteropHelper(this).EnsureHandle();
        var work = screen.WorkingArea;
        // Önce ekrana taşı: ölçek farklıysa pencerenin DPI'si o ekrana göre güncellensin.
        Win32.SetWindowPos(handle, 0, work.Left, work.Top, 100, 100, 0x14 /* NOZORDER | NOACTIVATE */);
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        _broad = Math.Min(Broad, work.Width / scale - Gap);
        int width = (int)Math.Round(_broad * scale);
        int height = (int)Math.Round(Math.Min(MaxHeightDip, work.Height / scale - 2 * Gap) * scale);
        int top = work.Top + (work.Height - height) / 2;
        Win32.SetWindowPos(handle, 0, work.Left, top, width, height, 0x14);
        Card.BeginAnimation(WidthProperty, null);
        Card.Width = CardWidth;
        Card.IsHitTestVisible = true;
        Animate(Card, OpacityProperty, 0, 1, 140);
        Animate(Slide, TranslateTransform.XProperty, -60, 0, 220);
        Show();
        Win32.SetWindowPos(handle, 0, work.Left, top, width, height, 0x14);
        Win32.FocusWindow(handle);
        Activate();
        if (_current != null) _current.Shown();
        else
        {
            var id = _tabs.ContainsKey(_store.Data.Tab) ? _store.Data.Tab : _tabs.Keys.First();
            _tabs[id].Button.IsChecked = true;
        }
    }

    internal void Leave()
    {
        if (!Open) return;
        _leaving = true;
        _current?.Hidden();
        Card.IsHitTestVisible = false;
        Animate(Slide, TranslateTransform.XProperty, 0, -40, 130);
        Animate(Card, OpacityProperty, 1, 0, 130, () =>
        {
            // Solarken yeniden açıldıysa gizleme.
            if (!_leaving) return;
            Hide();
            _leaving = false;
        });
    }

    double CardWidth => _store.Data.Wide ? _broad : Math.Min(Narrow, _broad);

    void Wide_Click(object sender, RoutedEventArgs e)
    {
        _store.Update(d => d.Wide = !d.Wide);
        UpdateWideButton();
        Animate(Card, WidthProperty, Card.ActualWidth, CardWidth, 220);
        _current?.SetWide(_store.Data.Wide);
    }

    void UpdateWideButton()
    {
        var name = _store.Data.Wide ? Lang.T("Daralt") : Lang.T("Genişlet");
        WideButton.Content = _store.Data.Wide ? "\uE76B" : "\uE76C";
        WideButton.ToolTip = name;
        AutomationProperties.SetName(WideButton, name);
    }

    void Close_Click(object sender, RoutedEventArgs e) => Leave();

    void Keys(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        if (_current?.Back() != true) Leave();
    }

    string? PickFolder(string title)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = title };
        return Pick(dialog) ? dialog.FolderName : null;
    }

    string? PickFile(string title, string filter)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = title, Filter = filter };
        return Pick(dialog) ? dialog.FileName : null;
    }

    bool Pick(Microsoft.Win32.CommonDialog dialog)
    {
        _hold = true;
        try { return dialog.ShowDialog(this) == true; }
        finally
        {
            _hold = false;
            Activate();
        }
    }

    static void Animate(IAnimatable target, DependencyProperty property, double from, double to, int ms, Action? done = null)
    {
        var animation = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        if (done != null) animation.Completed += (_, _) => done();
        target.BeginAnimation(property, animation);
    }
}
