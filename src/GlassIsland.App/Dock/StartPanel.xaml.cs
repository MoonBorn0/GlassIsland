using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GlassIsland.App.Launcher;
using GlassIsland.App.Native;
using GlassIsland.Core;

namespace GlassIsland.App.Dock;

internal partial class StartPanel : Window
{
    readonly LauncherBackend _catalog;
    readonly Action _options;

    internal StartPanel(LauncherBackend catalog, bool light, Action options)
    {
        _catalog = catalog;
        _options = options;
        InitializeComponent();
        if (light)
        {
            Card.Background = Brushes.WhiteSmoke;
            Foreground = Brushes.Black;
        }
        Query.CaretBrush = Foreground;
        // Sağ tık: uygulamanın kendi atlama listesi (Chrome → Yeni Gizli pencere, son dosyalar).
        var menu = JumpMenu.Create();
        Apps.ContextMenu = menu;
        Apps.ContextMenuOpening += (_, e) =>
        {
            var item = (e.OriginalSource as DependencyObject) is { } source
                ? ItemsControl.ContainerFromElement(Apps, source) is ListBoxItem { DataContext: LauncherItem found } ? found : null
                : null;
            if (item == null || !JumpMenu.Fill(menu, item.Id, Close)) e.Handled = true;
        };
        Deactivated += (_, _) => { if (IsVisible) Close(); };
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
        Show();
        Win32.SetWindowPos(handle, 0, left, bottom - height, width, height, 0x14);
        Win32.FocusWindow(handle);
        Activate();
        Query.Focus();
        for (int n = 0; n < 30 && _catalog.Applications.Count == 0; n++)
        {
            await Task.Delay(200);
            if (!IsVisible) return;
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
        Apps.ItemsSource = all ? apps.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToArray()
            : LauncherSearch.Rank(apps, Query.Text, max: apps.Count);
        Heading.Text = apps.Count == 0 ? "Uygulamalar yükleniyor…" : all ? "Tüm uygulamalar"
            : Apps.Items.Count == 0 ? "Sonuç bulunamadı" : "Arama sonuçları";
        Apps.SelectedIndex = Apps.Items.Count > 0 ? 0 : -1;
        if (Apps.SelectedItem != null) Apps.ScrollIntoView(Apps.SelectedItem);
    }

    void LoadIcon(object sender, RoutedEventArgs e)
    {
        if (sender is Image { DataContext: LauncherItem item } image) image.Source = _catalog.Icon(item);
    }

    void Keys(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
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

    void Options(object sender, RoutedEventArgs e) { Close(); _options(); }
    void Settings(object sender, RoutedEventArgs e)
    {
        Close();
        try { Process.Start(new ProcessStartInfo("ms-settings:") { UseShellExecute = true })?.Dispose(); }
        catch (Win32Exception ex) { MessageBox.Show(ex.Message, "GlassIsland"); }
    }

    void Power(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = (Button)sender };
        void Add(string label, Action action)
        {
            var entry = new MenuItem { Header = label };
            entry.Click += (_, _) => { Close(); action(); };
            menu.Items.Add(entry);
        }
        Add("Kilitle", () => LockWorkStation());
        Add("Yeniden başlat", () => ConfirmPower(true));
        Add("Bilgisayarı kapat", () => ConfirmPower(false));
        menu.IsOpen = true;
    }

    static void ConfirmPower(bool restart)
    {
        var question = restart ? "Bilgisayar yeniden başlatılsın mı?" : "Bilgisayar kapatılsın mı?";
        if (MessageBox.Show(question, "GlassIsland", MessageBoxButton.YesNo, MessageBoxImage.Question,
            MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try
        {
            using var process = Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "shutdown.exe"),
                restart ? "/r /t 0" : "/s /t 0") { CreateNoWindow = true, UseShellExecute = false });
        }
        catch (Win32Exception ex) { MessageBox.Show(ex.Message, "GlassIsland"); }
    }

    [DllImport("user32.dll")] static extern bool LockWorkStation();
}
