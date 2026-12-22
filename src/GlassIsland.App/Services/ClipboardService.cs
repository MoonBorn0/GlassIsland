using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using GlassIsland.Core;

namespace GlassIsland.App.Services;

/// <summary>Kopyalanan metinleri geçmişe ekler. Parola yöneticilerinin "geçmişe alma" diye işaretledikleri atlanır.</summary>
internal sealed class ClipboardService(ClipboardHistory history, AppSettings settings) : IDisposable
{
    const int WM_CLIPBOARDUPDATE = 0x031D;
    HwndSource? _source;
    DispatcherTimer? _retry;
    int _attempts;

    [DllImport("user32.dll")] static extern bool AddClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

    public void Start()
    {
        _source = new HwndSource(new HwndSourceParameters("GlassIsland.Clipboard")
        {
            ParentWindow = new IntPtr(-3), // HWND_MESSAGE
            WindowStyle = 0
        });
        _source.AddHook(OnMessage);
        AddClipboardFormatListener(_source.Handle);
        // Kopyalayan uygulama panoyu hâlâ açık tutuyor olabilir: kısa süre sonra, birkaç kez dene.
        _retry = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        _retry.Tick += (_, _) =>
        {
            if (Read() || ++_attempts >= 5) _retry.Stop();
        };
    }

    IntPtr OnMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WM_CLIPBOARDUPDATE && settings.ClipboardHistory)
        {
            _attempts = 0;
            _retry!.Stop();
            _retry.Start();
        }
        return IntPtr.Zero;
    }

    /// <summary>false: pano meşgul, yeniden dene.</summary>
    bool Read()
    {
        try
        {
            if (!settings.ClipboardHistory || System.Windows.Clipboard.GetDataObject() is not { } data) return true;
            if (data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing") || data.GetDataPresent("Clipboard Viewer Ignore")) return true;
            if (data.GetDataPresent("CanIncludeInClipboardHistory"))
            {
                // Değer okunamıyorsa da gizli say.
                if (data.GetData("CanIncludeInClipboardHistory") is not MemoryStream { Length: >= 4 } flag ||
                    BitConverter.ToInt32(flag.ToArray(), 0) == 0) return true;
            }
            if (data.GetDataPresent(DataFormats.UnicodeText)) history.Add(data.GetData(DataFormats.UnicodeText) as string);
            return true;
        }
        catch (COMException) { return false; }
        catch (Exception e) when (e is OutOfMemoryException or InvalidOperationException) { return true; }
    }

    public void Dispose()
    {
        _retry?.Stop();
        if (_source is not { IsDisposed: false }) return;
        RemoveClipboardFormatListener(_source.Handle);
        _source.Dispose();
    }
}
