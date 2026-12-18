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
        icon.IconMouseUp(e.ChangedButton, CursorParam(), System.Windows.Forms.SystemInformation.DoubleClickTime);
        Invoked?.Invoke();
    }

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
}
