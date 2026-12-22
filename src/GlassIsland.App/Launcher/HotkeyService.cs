using System;
using System.Windows.Interop;
using GlassIsland.App.Native;

namespace GlassIsland.App.Launcher;

internal sealed class HotkeyService : IDisposable
{
    const int Id = 1, WM_HOTKEY = 0x0312;
    const uint MOD_CONTROL = 2, MOD_NOREPEAT = 0x4000;
    internal const uint Space = 0x20, PrintScreen = 0x2C;
    readonly HwndSource _source;
    readonly Action _toggle;

    public bool Registered { get; }

    /// <param name="key">Ctrl ile birlikte basılacak tuşun sanal kodu.</param>
    public HotkeyService(uint key, Action toggle)
    {
        _toggle = toggle;
        _source = new HwndSource(new HwndSourceParameters("GlassIsland.Hotkey")
        {
            ParentWindow = new IntPtr(-3), // HWND_MESSAGE
            WindowStyle = 0
        });
        _source.AddHook(OnMessage);
        Registered = Win32.RegisterHotKey(_source.Handle, Id, MOD_CONTROL | MOD_NOREPEAT, key);
    }

    IntPtr OnMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WM_HOTKEY && wParam == Id)
        {
            handled = true;
            _toggle(); // HwndSource, başlatıcıyla aynı Dispatcher üzerinde.
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_source.IsDisposed) return;
        if (Registered) Win32.UnregisterHotKey(_source.Handle, Id);
        _source.RemoveHook(OnMessage);
        _source.Dispose();
    }
}
