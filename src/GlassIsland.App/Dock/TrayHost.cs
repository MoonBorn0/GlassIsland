using System;
using ManagedShell;
using ManagedShell.WindowsTray;

namespace GlassIsland.App.Dock;

/// <summary>
/// "Görev çubuğunun yerini al" açıkken GlassIsland sistem tepsisini kendisi barındırır (ManagedShell, RetroBar'ın
/// kullandığı yöntem): uygulamalar tepsi simgelerini bize gönderir; tıklama ve sağ tık menüleri uygulamaya iletilir.
/// Kapanınca ManagedShell "TaskbarCreated" yayınlar, simgeler Explorer'a döner.
/// </summary>
internal static class TrayHost
{
    static ShellManager? _shell;

    /// <summary>Etkin tepsi alanı; mod kapalıysa ya da başlatılamadıysa null.</summary>
    internal static NotificationArea? Area => _shell?.NotificationArea is { IsFailed: false } a ? a : null;

    internal static void Apply(bool enabled)
    {
        if (enabled == (_shell != null)) return;
        if (!enabled) { Stop(); return; }
        try
        {
            var config = ShellManager.DefaultShellConfig;
            config.EnableTasksService = false;
            config.AutoStartTasksService = false;
            config.EnableTrayService = true;
            config.AutoStartTrayService = false;
            _shell = new ShellManager(config);
            _shell.NotificationArea.SetAppBarMessageCallback(OnAppBarMessage);
            _shell.NotificationArea.Initialize();
            PlaceHost();
        }
        catch (Exception)
        {
            // Tepsi alınamazsa panel Explorer'ın erişilebilirlik listesine geri döner.
            Stop();
        }
    }

    /// <summary>
    /// Görev çubuğu durumunu soran uygulamalara (ve kendi dock'umuza) doğru cevap: görev çubuğu otomatik gizlenir.
    /// Diğer mesajlar Explorer'a iletilir.
    /// </summary>
    static IntPtr OnAppBarMessage(ManagedShell.Interop.NativeMethods.APPBARMSGDATAV3 amd, ref bool handled)
    {
        if (amd.dwMessage == 4 /* ABM_GETSTATE */)
        {
            handled = true;
            return 1; // ABS_AUTOHIDE
        }
        return IntPtr.Zero;
    }

    /// <summary>
    /// Görev çubuğunun yerini soranlar (bildirimler, tepsi menüleri) ana ekranın altını bulsun; ManagedShell'in
    /// varsayılanı ekranın üstünde 23 px'lik bir şerittir.
    /// </summary>
    static void PlaceHost()
    {
        var screen = System.Windows.Forms.Screen.PrimaryScreen;
        if (_shell == null || screen == null) return;
        var b = screen.Bounds;
        int height = (int)Math.Round(64 * GetDpiForSystem() / 96.0);
        _shell.NotificationArea.SetTrayHostSizeData(new TrayHostSizeData
        {
            rc = new ManagedShell.Interop.NativeMethods.Rect(b.Left, b.Bottom - height, b.Right, b.Bottom),
            edge = ManagedShell.Interop.NativeMethods.ABEdge.ABE_BOTTOM,
        });
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetDpiForSystem();

    internal static void Stop()
    {
        var shell = _shell;
        _shell = null;
        try { shell?.Dispose(); } catch (Exception) { }
    }
}
