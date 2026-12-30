using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;

namespace GlassIsland.App.Services;

/// <summary>
/// Claude ve ChatGPT/Codex bildirim kutularını ve seslerini kendileri çiziyor/çalıyor; Windows'un Rahatsız
/// Etmeyin modu bunları susturamıyor. Mod açıkken bu uygulamaların ses oturumlarını karıştırıcıdan kısar,
/// kapanınca yalnızca kendi kıstıklarımızı geri açar.
/// </summary>
internal sealed class DndAudioMute : IDisposable
{
    static readonly string[] Markers = [@"\WindowsApps\Claude_", "claude_pzs8sxrjxfjjc", @"\WindowsApps\OpenAI.Codex_"];

    // Windows'un ses hizmeti takılırsa bu iş dönmez; arayüzü dondurmasın diye arka planda, üst üste binmeden çalışır.
    readonly Timer _timer;
    readonly object _tick = new();
    bool _disposed;
    readonly Dictionary<uint, bool> _isTarget = new();
    readonly HashSet<string> _muted = new(); // ses oturumu örnek kimlikleri
    readonly object _lock = new();
    // Yeni açılan ses oturumunu anında yakalamak için dinlenen cihazlar (2 sn'lik kontrol ilk sesi kaçırırdı).
    readonly List<MMDevice> _watched = new();
    MMDeviceEnumerator? _enumerator;
    volatile bool _dnd;

    internal DndAudioMute()
    {
        _timer = new Timer(_ => Tick(), null, 2000, 2000);
    }

    void Tick()
    {
        if (!Monitor.TryEnter(_tick)) return;
        try
        {
            if (_disposed) return;
            bool dnd = WindowsFocusAssist.TryGetEnabled() == true;
            if (dnd && !_dnd) Watch();
            _dnd = dnd;
            Apply(dnd);
        }
        finally { Monitor.Exit(_tick); }
    }

    void Watch()
    {
        try
        {
            Unwatch();
            _enumerator = new MMDeviceEnumerator();
            foreach (var device in _enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                device.AudioSessionManager.OnSessionCreated += (_, created) =>
                {
                    if (!_dnd) return;
                    try
                    {
                        var session = new AudioSessionControl(created);
                        if (!IsTarget(session.GetProcessID)) return;
                        session.SimpleAudioVolume.Mute = true;
                        lock (_lock) _muted.Add(session.GetSessionInstanceIdentifier);
                    }
                    catch (Exception ex) when (ex is COMException or InvalidCastException) { }
                };
                _watched.Add(device);
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException) { }
    }

    void Unwatch()
    {
        foreach (var device in _watched) device.Dispose();
        _watched.Clear();
        _enumerator?.Dispose();
        _enumerator = null;
    }

    void Apply(bool dnd)
    {
        lock (_lock) ApplyLocked(dnd);
    }

    void ApplyLocked(bool dnd)
    {
        if (!dnd && _muted.Count == 0) return;
        try
        {
            using var devices = new MMDeviceEnumerator();
            foreach (var device in devices.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                using (device)
                {
                    var sessions = device.AudioSessionManager.Sessions;
                    for (int i = 0; i < sessions.Count; i++)
                    {
                        var session = sessions[i];
                        string id = session.GetSessionInstanceIdentifier;
                        if (dnd)
                        {
                            // Zaten kısıksa da bizim say: önceki çalışmadan (yeniden kurulum, çökme) kısık kalmış olabilir.
                            if (!IsTarget(session.GetProcessID)) continue;
                            if (!session.SimpleAudioVolume.Mute) session.SimpleAudioVolume.Mute = true;
                            _muted.Add(id);
                        }
                        else if (_muted.Contains(id)) session.SimpleAudioVolume.Mute = false;
                    }
                }
            }
            if (!dnd) _muted.Clear();
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException) { }
    }

    bool IsTarget(uint pid)
    {
        if (pid == 0) return false;
        lock (_isTarget) return IsTargetLocked(pid);
    }

    bool IsTargetLocked(uint pid)
    {
        if (_isTarget.TryGetValue(pid, out bool known)) return known;
        bool match = false;
        var handle = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (handle != IntPtr.Zero)
        {
            try
            {
                var path = new StringBuilder(1024);
                int size = path.Capacity;
                if (QueryFullProcessImageName(handle, 0, path, ref size))
                    foreach (var marker in Markers)
                        if (path.ToString().Contains(marker, StringComparison.OrdinalIgnoreCase)) match = true;
            }
            finally { CloseHandle(handle); }
        }
        if (_isTarget.Count > 512) _isTarget.Clear();
        return _isTarget[pid] = match;
    }

    public void Dispose()
    {
        _timer.Dispose();
        _dnd = false;
        // Uygulama kapanırken kıstığımız sesleri açık bırak; ses hizmeti takılıysa kapanışı bekletme.
        Task.Run(() =>
        {
            lock (_tick)
            {
                _disposed = true;
                Unwatch();
                Apply(false);
            }
        }).Wait(2000);
    }

    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder name, ref int size);
}
