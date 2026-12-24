using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using GlassIsland.App.Launcher;
using GlassIsland.App.Native;
using GlassIsland.Core;

namespace GlassIsland.App.Dock;

internal partial class StartPanel : Window
{
    readonly LauncherBackend _catalog;
    readonly Action _options;
    readonly Brush? _darkBg, _darkBorder;
    bool _powerOpen;

    /// <summary>Kapanış animasyonu sürüyor: Windows tuşu bu paneli açık saymasın.</summary>
    internal bool Leaving { get; private set; }

    internal StartPanel(LauncherBackend catalog, AppSettings settings, Action options)
    {
        _catalog = catalog;
        _options = options;
        InitializeComponent();
        _darkBg = Card.Background;
        _darkBorder = Card.BorderBrush;
        ApplySettings(settings);
        Account.Text = AccountName();
        Initial.Text = Account.Text[..1].ToUpper();
        Tray.Chosen += RunPower;
        // Sağ tık: uygulamanın kendi atlama listesi (Chrome → Yeni Gizli pencere, son dosyalar).
        var menu = JumpMenu.Create();
        Apps.ContextMenu = Tiles.ContextMenu = menu;
        void OpenMenu(object sender, ContextMenuEventArgs e)
        {
            if (e.OriginalSource is not FrameworkElement { DataContext: LauncherItem item }) { e.Handled = true; return; }
            MenuItem? remove = null;
            if (sender == Tiles)
            {
                remove = new MenuItem { Header = "Sık kullanılanlardan kaldır" };
                remove.Click += (_, _) => { _catalog.RemovePinned(item); Populate(); };
            }
            if (!JumpMenu.Fill(menu, item.Id, Close, remove)) e.Handled = true;
        }
        Apps.ContextMenuOpening += OpenMenu;
        Tiles.ContextMenuOpening += OpenMenu;
        Deactivated += (_, _) => { if (IsVisible && !Leaving) Close(); };
    }

    internal void ApplySettings(AppSettings settings)
    {
        if (settings.LightGlass)
        {
            Card.Background = Brushes.WhiteSmoke;
            Card.BorderBrush = _darkBorder;
            Foreground = Brushes.Black;
        }
        else
        {
            Card.Background = GlassPaint.Fill(settings, GlassPaint.PopupAlpha(settings)) ?? _darkBg;
            Card.BorderBrush = GlassPaint.Rim(settings) ?? _darkBorder;
            Foreground = Brushes.White;
        }
        Card.Effect = ContentRoot.Effect = GlassPaint.TextShadow(settings);
        Query.CaretBrush = Foreground;
    }

    internal async void Open(FrameworkElement anchor)
    {
        var owner = GetWindow(anchor);
        if (owner == null || !owner.IsVisible) { Close(); return; }
        void OnOwnerClosed(object? sender, EventArgs e) => Close();
        owner.Closed += OnOwnerClosed;
        Closed += (_, _) => owner.Closed -= OnOwnerClosed;
        var point = anchor.PointToScreen(new Point(0, 0));
        var dpi = VisualTreeHelper.GetDpi(anchor);
        var work = System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(owner).Handle).WorkingArea;
        int width = Math.Min(work.Width, (int)Math.Round(Width * dpi.DpiScaleX));
        int left = Math.Clamp((int)point.X, work.Left, work.Right - width);
        int bottom = Math.Min(work.Bottom - 6, (int)(point.Y - 16 * dpi.DpiScaleY));
        if (bottom < work.Top + 160 * dpi.DpiScaleY) bottom = work.Bottom - 6;
        int height = Math.Min((int)Math.Round(Height * dpi.DpiScaleY), bottom - work.Top - 8);
        var handle = new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle();
        Win32.SetWindowPos(handle, 0, left, bottom - height, width, height, 0x14);
        _catalog.Refresh();
        Populate();
        Animate(Card, OpacityProperty, 0, 1, 140);
        Animate(Slide, TranslateTransform.YProperty, 14, 0, 220);
        Show();
        Win32.SetWindowPos(handle, 0, left, bottom - height, width, height, 0x14);
        Win32.FocusWindow(handle);
        Activate();
        Query.Focus();
        for (int n = 0; n < 30 && _catalog.Applications.Count == 0; n++)
        {
            await Task.Delay(200);
            if (!IsVisible || Leaving) return;
            if (_catalog.Applications.Count > 0) Populate();
        }
        if (_catalog.Applications.Count == 0) Heading.Text = "Uygulama listesi alınamadı";
    }

    void Filter(object sender, TextChangedEventArgs e) => Populate();

    void Populate()
    {
        var apps = _catalog.Applications;
        bool all = string.IsNullOrWhiteSpace(Query.Text);
        Hint.Visibility = Query.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
        if (all)
        {
            Tiles.ItemsSource = _catalog.Pinned(10);
            var view = new ListCollectionView(apps.OrderBy(a => Letter(a.Name) != "#").ThenBy(a => a.Name.TrimStart(),
                StringComparer.CurrentCultureIgnoreCase).ToArray());
            view.GroupDescriptions.Add(new LetterGroups());
            Apps.ItemsSource = view;
        }
        else Apps.ItemsSource = LauncherSearch.Rank(apps, Query.Text, max: apps.Count);
        Frequent.Visibility = all && Tiles.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Heading.Text = apps.Count == 0 ? "Uygulamalar yükleniyor…" : all ? "Tüm uygulamalar"
            : Apps.Items.Count == 0 ? "Sonuç bulunamadı" : "Arama sonuçları";
        // Seçim yalnızca aramada: boş panelde Enter alfabenin ilk uygulamasını açmasın.
        Apps.SelectedIndex = !all && Apps.Items.Count > 0 ? 0 : -1;
        if (Apps.SelectedItem != null) Apps.ScrollIntoView(Apps.SelectedItem);
    }

    static string Letter(string name)
    {
        var text = name.TrimStart();
        return text.Length > 0 && char.IsLetter(text[0]) ? char.ToUpper(text[0]).ToString() : "#";
    }

    /// <summary>Alfabetik listenin harf başlıkları.</summary>
    sealed class LetterGroups : GroupDescription
    {
        public override object GroupNameFromItem(object item, int level, System.Globalization.CultureInfo culture) =>
            Letter(((LauncherItem)item).Name);
    }

    void LaunchTile(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: LauncherItem item }) return;
        Close();
        _catalog.Activate(item);
    }

    void LoadIcon(object sender, RoutedEventArgs e)
    {
        if (sender is Image { DataContext: LauncherItem item } image) image.Source = _catalog.Icon(item);
    }

    void Keys(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (Tray.Back()) { }
            else if (_powerOpen) { ShowPower(false); Query.Focus(); }
            else Close();
        }
        else if (e.Key == Key.Enter && (Query.IsKeyboardFocused || Apps.IsKeyboardFocusWithin)) Launch(Apps, e);
        else if (e.Key is Key.Up or Key.Down && Apps.Items.Count > 0 && Query.IsKeyboardFocused)
        {
            Apps.SelectedIndex = Math.Clamp(Apps.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, Apps.Items.Count - 1);
            Apps.ScrollIntoView(Apps.SelectedItem);
        }
        else return;
        e.Handled = true;
    }

    void Launch(object sender, RoutedEventArgs e)
    {
        if (Apps.SelectedItem is not LauncherItem item) return;
        Close();
        _catalog.Activate(item);
    }

    void Options(object sender, RoutedEventArgs e)
    {
        Close();
        _options();
    }
    void Settings(object sender, RoutedEventArgs e)
    {
        Close();
        try { Process.Start(new ProcessStartInfo("ms-settings:") { UseShellExecute = true })?.Dispose(); }
        catch (Win32Exception ex) { MessageBox.Show(ex.Message, "GlassIsland"); }
    }

    void Power(object sender, RoutedEventArgs e)
    {
        ShowPower(!_powerOpen);
        if (_powerOpen) Tray.FocusFirst(); else Query.Focus();
    }

    /// <summary>Güç bölümü ayrı menü değil: panelin altından açılır, liste yukarı çekilip soluklaşır.</summary>
    void ShowPower(bool open)
    {
        _powerOpen = open;
        Tray.Reset();
        PowerHost.IsEnabled = open;
        PowerButton.Tag = open ? "open" : null;
        Tray.Measure(new Size(Math.Max(1, PowerHost.ActualWidth), double.PositiveInfinity));
        Animate(PowerHost, HeightProperty, PowerHost.ActualHeight, open ? Tray.DesiredSize.Height : 0, 220);
        Animate(Apps, OpacityProperty, Apps.Opacity, open ? .4 : 1, 220);
        Animate(Frequent, OpacityProperty, Frequent.Opacity, open ? .4 : 1, 220);
    }

    void RunPower(PowerAction action)
    {
        Close();
        try { PowerActions.Run(action); }
        catch (Win32Exception ex) { MessageBox.Show(ex.Message, "GlassIsland"); }
    }

    /// <summary>Kapanırken kısa bir solma: ilk Close animasyonu başlatır, biten animasyon gerçekten kapatır.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel || Leaving || !IsVisible) return;
        Leaving = true;
        e.Cancel = true;
        Tray.Reset(); // solarken geri sayım bitmesin
        IsHitTestVisible = false;
        Animate(Slide, TranslateTransform.YProperty, 0, 10, 120);
        Animate(Card, OpacityProperty, Card.Opacity, 0, 120, Close);
    }

    static void Animate(IAnimatable target, DependencyProperty property, double from, double to, int ms, Action? done = null)
    {
        var animation = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        if (done != null) animation.Completed += (_, _) => done();
        target.BeginAnimation(property, animation);
    }

    static string AccountName()
    {
        var name = new System.Text.StringBuilder(256);
        int size = name.Capacity;
        return GetUserNameExW(3 /* NameDisplay */, name, ref size) && name.Length > 0 ? name.ToString() : Environment.UserName;
    }

    [DllImport("secur32.dll", CharSet = CharSet.Unicode)]
    static extern bool GetUserNameExW(int format, System.Text.StringBuilder name, ref int size);
}
