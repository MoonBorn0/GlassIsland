using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using GlassIsland.App.Launcher;
using GlassIsland.App.Native;

namespace GlassIsland.App.Dock;

public partial class BackgroundAppsPopup : Popup
{
    sealed record Entry(string Name, string Hint, ImageSource? Icon, nint Handle, uint Pid)
    {
        public string Action => Handle == 0 ? "Aç" : "Öne getir";
    }

    public BackgroundAppsPopup()
    {
        InitializeComponent();
        LightDismiss.Attach(this);
        Opened += async (_, _) =>
        {
            if (TrayHost.Area is { } area)
            {
                TrayIcons.ItemsSource = area.TrayIcons;
                TrayIcons.Visibility = Visibility.Visible;
                TrayList.Visibility = Visibility.Collapsed;
                TrayStatus.Text = "Sol tık açar, sağ tık uygulamanın menüsünü gösterir.";
                return;
            }
            try
            {
                var items = await Task.Run(TrayAccessibility.Read).WaitAsync(TimeSpan.FromSeconds(4));
                items.RemoveAll(item => item.Name == "GlassIsland");
                if (!IsOpen) return;
                if (items.Count == 0)
                {
                    TrayStatus.Text = "Explorer erişilebilir tepsi simgesi sunmadı.";
                    return;
                }
                TrayItems.ItemsSource = items;
                TrayStatus.Text = "Menü için sağ tıklayın. Yalnızca Explorer’ın erişime açtığı simgeler görünür.";
            }
            catch (Exception) { TrayStatus.Text = "Tepsiye erişilemedi. Çalışan uygulamaları aşağıdan açabilirsiniz."; }
        };
        Opened += async (_, _) =>
        {
            try
            {
                var entries = await Task.Run(Scan);
                if (!IsOpen) return;
                Rows.ItemsSource = entries;
                if (entries.Count == 0) Status.Text = "Uygun uygulama bulunamadı.";
                else Status.Visibility = Visibility.Collapsed;
            }
            catch (Exception) { Status.Text = "Uygulamalar listelenemedi."; }
        };
    }

    // ---- Gerçek tepsi simgeleri: fare olaylarını uygulamaya ilet (ManagedShell NotifyIcon). ----

    static uint CursorParam()
    {
        GetCursorPos(out var p);
        return (uint)((p.Y << 16) | (p.X & 0xFFFF));
    }

    static ManagedShell.WindowsTray.NotifyIcon? IconOf(object sender) =>
        (sender as FrameworkElement)?.DataContext as ManagedShell.WindowsTray.NotifyIcon;

    void IconEnter(object sender, System.Windows.Input.MouseEventArgs e) => IconOf(sender)?.IconMouseEnter(CursorParam());
    void IconLeave(object sender, System.Windows.Input.MouseEventArgs e) => IconOf(sender)?.IconMouseLeave(CursorParam());
    void IconMove(object sender, System.Windows.Input.MouseEventArgs e) => IconOf(sender)?.IconMouseMove(CursorParam());

    void IconDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (IconOf(sender) is not { } icon) return;
        e.Handled = true;
        icon.IconMouseDown(e.ChangedButton, CursorParam(), System.Windows.Forms.SystemInformation.DoubleClickTime);
    }

    void IconUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (IconOf(sender) is not { } icon) return;
        e.Handled = true;
        icon.IconMouseUp(e.ChangedButton, CursorParam(), System.Windows.Forms.SystemInformation.DoubleClickTime);
        // Uygulamanın penceresi ya da menüsü açılır; panel kapanır (gerçek tepsi taşma paneli gibi).
        IsOpen = false;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct POINT { public int X, Y; }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);

    void TrayOpen(object sender, RoutedEventArgs e) => ActivateTray(sender, false);
    void TrayMenu(object sender, RoutedEventArgs e) => ActivateTray(sender, true);
    void TrayRightClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        ActivateTray(sender, true);
    }

    async void ActivateTray(object sender, bool menu)
    {
        if (sender is not Button { DataContext: TrayAccessibility.Item item }) return;
        // Release popup capture before the application's native menu opens.
        IsOpen = false;
        try
        {
            if (await Task.Run(() => TrayAccessibility.Activate(item, menu))) return;
        }
        catch (Exception) { /* A stale element or unsupported action. */ }
        MessageBox.Show(menu ? "Bu simgenin sağ tık menüsüne erişilemedi." : "Bu tepsi simgesi açılamadı.",
            "GlassIsland", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    static List<Entry> Scan()
    {
        var windows = OpenWindow.Scan().Values;
        var visible = windows.Select(w => w.Exe).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var background = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var self = Process.GetCurrentProcess();
        int session = self.SessionId;
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.SessionId == session && process.MainModule?.FileName is { } exe &&
                        !visible.Contains(exe) && !exe.Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
                        background.Add(exe);
                }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException or NotSupportedException) { }
            }
        }

        // Only offer desktop applications with an actual launch shortcut.
        // Never start arbitrary helper processes or replay process arguments.
        var entries = new List<Entry>();
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (var folder in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms })
        {
            string root = Environment.GetFolderPath(folder);
            if (!Directory.Exists(root)) continue;
            foreach (var path in Directory.EnumerateFiles(root, "*.lnk", options))
            {
                var app = DockInventory.ReadLink(path);
                if (app.Exe == null || !background.Remove(app.Exe)) continue;
                entries.Add(new(app.Name, path, ShellIcon.Load(path), 0, 0));
            }
        }
        entries.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name));
        foreach (var window in windows)
            entries.Add(new(window.Item.Name, window.Item.Detail ?? window.Item.Name,
                window.Exe == null ? null : ShellIcon.Load(window.Exe), window.Handle, window.ProcessId));
        return entries;
    }

    void OpenApp(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: Entry entry }) return;
        if (entry.Handle == 0) Launch(entry.Hint);
        else if (Win32.GetWindowThreadProcessId(entry.Handle, out uint pid) != 0 && pid == entry.Pid)
        {
            IsOpen = false;
            Win32.FocusWindow(entry.Handle);
        }
        else ShowError("Pencere artık açık değil.");
    }

    internal event Action? SettingsRequested;

    void OwnMenu(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        OpenSettings(sender, e);
    }

    void OpenSettings(object sender, RoutedEventArgs e)
    {
        IsOpen = false;
        SettingsRequested?.Invoke();
    }

    void Launch(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
            IsOpen = false;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException)
        {
            ShowError("Kısayol açılamadı.");
        }
    }

    void ShowError(string message)
    {
        Status.Text = message;
        Status.Visibility = Visibility.Visible;
    }
}
