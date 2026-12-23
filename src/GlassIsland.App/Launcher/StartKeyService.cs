using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using GlassIsland.Core;

namespace GlassIsland.App.Launcher;

// Keep the shell's Win-down and all shortcuts intact. Only a bare release
// needs to be replaced, otherwise Explorer would open Start as well.
internal sealed class StartKeyService(Dispatcher ui, Action toggle) : IDisposable
{
    Dispatcher? _worker;
    bool _enabled;
    nint _hook;
    DispatcherTimer? _refresh;
    long _lastWin;
    HookProc? _callback;
    StartGesture _gesture = new();

    internal void Enable(bool enabled)
    {
        if (_enabled == enabled) return;
        _enabled = enabled;
        if (enabled && _worker == null)
        {
            using var ready = new ManualResetEventSlim();
            var thread = new Thread(() =>
            {
                _worker = Dispatcher.CurrentDispatcher;
                ready.Set();
                Dispatcher.Run();
            }) { IsBackground = true, Name = "GlassIsland.StartKey", Priority = ThreadPriority.Highest };
            thread.Start();
            ready.Wait();
        }
        _worker?.Invoke(() =>
        {
            if (enabled)
            {
                _gesture = new();
                _callback = OnKey;
                _hook = SetWindowsHookExW(13, _callback, GetModuleHandleW(null), 0);
                if (_hook == 0) _enabled = false;
                _refresh ??= new DispatcherTimer(TimeSpan.FromSeconds(20), DispatcherPriority.Normal, (_, _) => Refresh(), _worker);
                _refresh.Start();
            }
            else if (_hook != 0)
            {
                _refresh?.Stop();
                UnhookWindowsHookEx(_hook);
                _hook = 0;
            }
        });
    }

    // Bilgisayar çok yoğunken geç yanıt veren kancayı Windows haber vermeden kaldırır; durumu sorulamadığı
    // için kanca düzenli yenilenir. Önce yenisi kurulur ki arada basılan tuş kaçmasın.
    void Refresh()
    {
        if (_hook == 0 || Held(0x5B) || Held(0x5C)) return;
        var next = SetWindowsHookExW(13, _callback!, GetModuleHandleW(null), 0);
        if (next == 0) return;
        UnhookWindowsHookEx(_hook);
        _hook = next;
    }

    nint OnKey(int code, nint message, nint data)
    {
        if (code == 0 && (Marshal.ReadInt32(data, 8) & 0x10) == 0) // ignore synthetic input
        {
            int key = Marshal.ReadInt32(data);
            bool down = message is 0x100 or 0x104;
            bool modifier = key is 0x5B or 0x5C &&
                (Held(0x10) || Held(0x11) || Held(0x12) || Held(1) || Held(2));
            // Yineleme kısa aralıkla gelir; Win+L sonrası tuş basılı sanılsa bile yeni basış yineleme sayılmaz.
            bool repeat = down && Held(key) && Environment.TickCount64 - _lastWin < 1200;
            if (down && key is (0x5B or 0x5C)) _lastWin = Environment.TickCount64;
            if (_gesture.Update(key, down, modifier, repeat) && !ui.HasShutdownStarted)
            {
                // An unassigned key masks the shell's standalone Win gesture.
                // Reissue the release so Windows never sees a stuck modifier.
                Input[] sequence = [new(0xE8, 0), new(0xE8, 2), new((ushort)key, 3)];
                if (SendInput(3, sequence, Marshal.SizeOf<Input>()) == 3)
                {
                    ui.BeginInvoke(DispatcherPriority.Input, toggle);
                    return 1;
                }
            }
        }
        return CallNextHookEx(0, code, message, data);
    }

    static bool Held(int vk) => GetAsyncKeyState(vk) < 0;

    public void Dispose()
    {
        Enable(false);
        _worker?.BeginInvokeShutdown(DispatcherPriority.Send);
        _worker = null;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Input
    {
        public uint Type;
        public Payload Data;
        public Input(ushort key, uint flags)
        {
            Type = 1;
            Data = new Payload { Key = key, Flags = flags };
        }
    }

    // INPUT's union is sized and aligned by MOUSEINPUT on both x86 and x64.
    [StructLayout(LayoutKind.Explicit)]
    struct Payload
    {
        [FieldOffset(0)] public ushort Key;
        [FieldOffset(4)] public uint Flags;
        [FieldOffset(0)] public MouseInput Padding;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MouseInput
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public nuint Extra;
    }

    delegate nint HookProc(int code, nint message, nint data);
    [DllImport("user32.dll")] static extern nint SetWindowsHookExW(int type, HookProc callback, nint module, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern nint GetModuleHandleW(string? module);
}
