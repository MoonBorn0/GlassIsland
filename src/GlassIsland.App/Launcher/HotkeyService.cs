using System;
using System.Windows.Interop;
using GlassIsland.App.Native;

namespace GlassIsland.App.Launcher;

internal sealed class HotkeyService : IDisposable
{
    const int Id = 1, WM_HOTKEY = 0x0312;
    const uint MOD_CONTROL = 2, MOD_NOREPEAT = 0x4000, VK_SPACE = 0x20;
    readonly HwndSource _source;
    readonly Action _toggle;

    public bool Registered { get; }

    public HotkeyService(Action toggle)
    {
        _toggle = toggle;
        _source = new HwndSource(new HwndSourceParameters("GlassIsland.Hotkey")
        {
            ParentWindow = new IntPtr(-3), // HWND_MESSAGE
            WindowStyle = 0
        });
        _source.AddHook(OnMessage);
        Registered = Win32.RegisterHotKey(_source.Handle, Id, MOD_CONTROL | MOD_NOREPEAT, VK_SPACE);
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
