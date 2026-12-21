using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using System.Threading;
using GlassIsland.Core;
using Microsoft.Win32;

namespace GlassIsland.App.Services;

/// <summary>
/// Mikrofonu/kamerayı kullanan uygulamaları Windows'un gizlilik kayıtlarından okur: kullanım sürerken bitiş zamanı 0'dır.
/// Belgelenmemiş bir kayıttır; okunamazsa gösterge hiç çıkmaz.
/// </summary>
internal sealed class CaptureService(IslandWindow window) : IDisposable
{
    const string Root = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";
    Timer? _timer;
    int _busy;
    string _shown = "";

    public void Start() => _timer = new Timer(_ => Poll(), null, 2000, 2000);

    void Poll()
    {
        if (Interlocked.Exchange(ref _busy, 1) != 0) return;
        try
        {
            var use = new CaptureUse(InUse("microphone"), InUse("webcam"));
            var text = use.Describe();
            if (text == _shown) return;
            _shown = text;
            window.Dispatcher.BeginInvoke(() => { window.Machine.SetCapture(use); window.Refresh(); });
        }
        catch (Exception e) when (e is IOException or SecurityException or UnauthorizedAccessException) { }
        finally { Interlocked.Exchange(ref _busy, 0); }
    }

    static List<string> InUse(string device)
    {
        var apps = new List<string>();
        using var store = Registry.CurrentUser.OpenSubKey(Root + device);
        if (store == null) return apps;
        Collect(store, packaged: true, apps);
        using var desktop = store.OpenSubKey("NonPackaged");
        if (desktop != null) Collect(desktop, packaged: false, apps);
        return apps;
    }

    static void Collect(RegistryKey parent, bool packaged, List<string> apps)
    {
        foreach (var name in parent.GetSubKeyNames().Where(n => n != "NonPackaged"))
        {
            using var key = parent.OpenSubKey(name);
            if (key?.GetValue("LastUsedTimeStop") is not 0L || key.GetValue("LastUsedTimeStart") is null or 0L) continue;
            var app = CaptureUse.AppName(name, packaged);
            // Çöken bir uygulamanın kaydı 0'da takılı kalabilir; çalışmıyorsa sayma.
            if (packaged || IsRunning(app)) apps.Add(app);
        }
    }

    static bool IsRunning(string name)
    {
        var found = Process.GetProcessesByName(name);
        foreach (var process in found) process.Dispose();
        return found.Length > 0;
    }

    public void Dispose() => _timer?.Dispose();
}
