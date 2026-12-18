using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace GlassIsland.App.Dock;

/// <summary>
/// Dock odak almayan bir pencere olduğu için WPF Popup'ın StaysOpen=False kapanması güvenilir değil. Açık panel
/// dışında bir yere tıklanınca ya da Esc'e basılınca paneli kapatır (gerçek görev çubuğu panelleri gibi).
/// </summary>
internal static class LightDismiss
{
    static int _open;

    /// <summary>Dock'tan açılmış bir panel açık: dock otomatik gizlenmesin.</summary>
    internal static bool AnyOpen => _open > 0;

    internal static void Attach(Popup popup)
    {
        popup.StaysOpen = true;
        var timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(30) };
        bool wasDown = true; // açan tıklamanın kendisini sayma
        timer.Tick += (_, _) =>
        {
            if (!popup.IsOpen) return;
            if (Pressed(0x1B /* Esc */)) { popup.IsOpen = false; return; }
            bool down = Pressed(0x01) || Pressed(0x02) || Pressed(0x04);
            if (down && !wasDown && !Inside(popup)) popup.IsOpen = false;
            wasDown = down;
        };
        popup.Opened += (_, _) => { _open++; wasDown = true; timer.Start(); };
        popup.Closed += (_, _) => { _open = Math.Max(0, _open - 1); timer.Stop(); };
    }

    static bool Inside(Popup popup)
    {
        if (popup.Child is not FrameworkElement child || PresentationSource.FromVisual(child) == null) return false;
        if (!GetCursorPos(out var p)) return true;
        var tl = child.PointToScreen(new Point(0, 0));
        var br = child.PointToScreen(new Point(child.ActualWidth, child.ActualHeight));
        if (p.X >= tl.X && p.X <= br.X && p.Y >= tl.Y && p.Y <= br.Y) return true;
        // Panelin açtığı düğmeye yeniden tıklamak: düğmenin kendi Click'i kapatsın.
        if (popup.PlacementTarget is FrameworkElement target && PresentationSource.FromVisual(target) != null)
        {
            var a = target.PointToScreen(new Point(0, 0));
            var b = target.PointToScreen(new Point(target.ActualWidth, target.ActualHeight));
            if (p.X >= a.X && p.X <= b.X && p.Y >= a.Y && p.Y <= b.Y) return true;
        }
        return false;
    }

    static bool Pressed(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
}
