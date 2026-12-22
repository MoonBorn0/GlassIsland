using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace GlassIsland.App.Dock;

internal enum PowerAction { Lock, Sleep, Hibernate, SignOut, Restart, ShutDown }

internal static class PowerActions
{
    // winnt.h: SYSTEM_POWER_CAPABILITIES içindeki tek baytlık alanlar.
    const int SystemS1 = 3, SystemS2 = 4, SystemS3 = 5, SystemS4 = 6, HiberFilePresent = 8, AoAc = 20;
    const uint WM_SYSCOMMAND = 0x0112, SC_MONITORPOWER = 0xF170;

    static byte[] Capabilities()
    {
        var data = new byte[128];
        if (!GetPwrCapabilities(data)) throw new Win32Exception();
        return data;
    }

    internal static bool Available(PowerAction action)
    {
        if (action is not (PowerAction.Sleep or PowerAction.Hibernate)) return true;
        var caps = Capabilities();
        return action == PowerAction.Sleep
            ? (caps[SystemS1] | caps[SystemS2] | caps[SystemS3] | caps[AoAc]) != 0
            : caps[SystemS4] != 0 && caps[HiberFilePresent] != 0;
    }

    internal static void Run(PowerAction action)
    {
        switch (action)
        {
            case PowerAction.Lock:
                if (!LockWorkStation()) throw new Win32Exception();
                break;
            case PowerAction.Sleep:
            case PowerAction.Hibernate:
                RunInBackground(() => Suspend(action == PowerAction.Hibernate));
                break;
            case PowerAction.SignOut:
                if (!ExitWindowsEx(0, 0x80000000 | 0x00040000)) throw new Win32Exception();
                break;
            case PowerAction.Restart:
            case PowerAction.ShutDown:
                RunInBackground(() =>
                {
                    using var process = Process.Start(new ProcessStartInfo
                    {
                        FileName = Path.Combine(Environment.SystemDirectory, "shutdown.exe"),
                        Arguments = action == PowerAction.Restart ? "/r /t 0" : "/s /t 0",
                        UseShellExecute = false,
                        CreateNoWindow = true
                    }) ?? throw new Win32Exception();
                    process.WaitForExit();
                    if (process.ExitCode != 0) throw new Win32Exception(process.ExitCode);
                });
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(action));
        }
    }

    static void Suspend(bool hibernate)
    {
        if (!hibernate)
        {
            var caps = Capabilities();
            if (caps[AoAc] != 0 && caps[SystemS3] == 0)
            {
                var shell = GetShellWindow();
                if (shell == 0) throw new Win32Exception(1400);
                if (!PostMessageW(shell, WM_SYSCOMMAND, SC_MONITORPOWER, 2)) throw new Win32Exception();
                return;
            }
        }
        if (!SetSuspendState(hibernate, false, false)) throw new Win32Exception();
    }

    // Arayüz mesajları işlenirken hata çağırana dönebilsin.
    static void RunInBackground(Action work)
    {
        if (Dispatcher.FromThread(Thread.CurrentThread) == null)
        {
            work();
            return;
        }

        var frame = new DispatcherFrame();
        var task = Task.Run(work);
        task.ConfigureAwait(false).GetAwaiter().OnCompleted(() => frame.Continue = false);
        Dispatcher.PushFrame(frame);
        if (task.IsCompleted) task.GetAwaiter().GetResult();
    }

    [DllImport("powrprof.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    static extern bool GetPwrCapabilities([Out] byte[] data);

    [DllImport("powrprof.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    static extern bool SetSuspendState([MarshalAs(UnmanagedType.U1)] bool hibernate,
        [MarshalAs(UnmanagedType.U1)] bool force, [MarshalAs(UnmanagedType.U1)] bool disableWake);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool LockWorkStation();

    [DllImport("user32.dll")]
    static extern nint GetShellWindow();

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool PostMessageW(nint window, uint message, nuint wParam, nint lParam);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool ExitWindowsEx(uint flags, uint reason);
}
