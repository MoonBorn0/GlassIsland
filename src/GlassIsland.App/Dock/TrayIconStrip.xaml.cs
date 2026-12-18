using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ManagedShell.WindowsTray;

namespace GlassIsland.App.Dock;

/// <summary>Tepsi sunucusundaki simgeler; tepsi panelinde ve hızlı ayarlarda ortak.</summary>
public partial class TrayIconStrip : UserControl
{
    public TrayIconStrip() => InitializeComponent();

    /// <summary>Bir simgeye tıklandı (uygulamanın penceresi ya da menüsü açılır): barındıran panel kapansın.</summary>
    internal event Action? Invoked;

    /// <summary>Tepsi sunucusu çalışıyorsa simgeleri bağlar; çalışmıyorsa false.</summary>
    internal bool Bind()
    {
        if (TrayHost.Area is not { } area) return false;
        Icons.ItemsSource = area.TrayIcons;
        return true;
    }

    static uint CursorParam()
    {
        GetCursorPos(out var p);
        return (uint)((p.Y << 16) | (p.X & 0xFFFF));
    }

    static NotifyIcon? IconOf(object sender) => (sender as FrameworkElement)?.DataContext as NotifyIcon;

    void IconEnter(object sender, MouseEventArgs e) => IconOf(sender)?.IconMouseEnter(CursorParam());
    void IconLeave(object sender, MouseEventArgs e) => IconOf(sender)?.IconMouseLeave(CursorParam());
    void IconMove(object sender, MouseEventArgs e) => IconOf(sender)?.IconMouseMove(CursorParam());

    void IconDown(object sender, MouseButtonEventArgs e)
    {
        if (IconOf(sender) is not { } icon) return;
        e.Handled = true;
        icon.IconMouseDown(e.ChangedButton, CursorParam(), System.Windows.Forms.SystemInformation.DoubleClickTime);
    }

    void IconUp(object sender, MouseButtonEventArgs e)
    {
        if (IconOf(sender) is not { } icon) return;
        e.Handled = true;
        uint mouse = CursorParam();
        var before = e.ChangedButton == MouseButton.Left ? VisibleWindows(icon.HWnd) : null;
        icon.IconMouseUp(e.ChangedButton, mouse, System.Windows.Forms.SystemInformation.DoubleClickTime);
        Invoked?.Invoke();
        if (before != null) _ = OpenOnDoubleClickAsync(icon, mouse, before);
    }

    /// <summary>
    /// Bazı uygulamalar penceresini yalnızca çift tıklamada açar; panel ilk tıklamada kapandığı için
    /// çift tıklama yapılamaz. Tek tıklama bir pencere ya da menü açmadıysa çift tıklamayı biz göndeririz.
    /// </summary>
    static async System.Threading.Tasks.Task OpenOnDoubleClickAsync(NotifyIcon icon, uint mouse, System.Collections.Generic.HashSet<nint> before)
    {
        await System.Threading.Tasks.Task.Delay(400);
        GetWindowThreadProcessId(icon.HWnd, out uint pid);
        GetWindowThreadProcessId(GetForegroundWindow(), out uint foreground);
        if (pid == 0 || foreground == pid || !VisibleWindows(icon.HWnd).IsSubsetOf(before)) return;
        // Çok büyük çift tıklama süresi: ManagedShell'in bu tıklamayı çift tıklama (WM_LBUTTONDBLCLK) saymasını sağlar.
        icon.IconMouseDown(MouseButton.Left, mouse, int.MaxValue);
        icon.IconMouseUp(MouseButton.Left, mouse, int.MaxValue);
    }

    /// <summary>Simgenin sahibi olan sürecin görünür üst düzey pencereleri (menüler dahil).</summary>
    static System.Collections.Generic.HashSet<nint> VisibleWindows(nint iconWindow)
    {
        var set = new System.Collections.Generic.HashSet<nint>();
        GetWindowThreadProcessId(iconWindow, out uint pid);
        if (pid == 0) return set;
        EnumWindows((hwnd, _) =>
        {
            if (IsWindowVisible(hwnd) && GetWindowThreadProcessId(hwnd, out uint owner) != 0 && owner == pid) set.Add(hwnd);
            return true;
        }, 0);
        return set;
    }

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    delegate bool EnumWindowsProc(nint hwnd, nint lParam);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc callback, nint lParam);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
}
