using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using GlassIsland.Core;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace GlassIsland.App.Services;

/// <summary>
/// Mikrofonu ve kamerayı kullanan uygulamalar: mikrofon açık kayıt oturumlarından, kamera Media Foundation'ın etkinlik
/// izleyicisinden. Gizlilik kayıt defteri (ConsentStore) kullanılmaz: Windows 11'in yeni sürümleri oraya artık yazmıyor.
/// </summary>
internal sealed class CaptureService(IslandWindow window) : IDisposable
{
    readonly CameraMonitor _camera = new();
    Timer? _timer;
    int _busy;
    bool _disposed;
    string _shown = "";

    public void Start() => _timer = new Timer(_ => Poll(), null, 2000, 2000);

    void Poll()
    {
        if (Interlocked.Exchange(ref _busy, 1) != 0) return;
        try
        {
            _camera.EnsureStarted();
            var use = new CaptureUse(Names(MicrophoneProcesses()), Names(_camera.Processes()));
            var text = use.Describe();
            if (text == _shown) return;
            _shown = text;
            window.Dispatcher.BeginInvoke(() => { if (_disposed) return; window.Machine.SetCapture(use); window.Refresh(); });
        }
        catch (Exception e) when (e is COMException or InvalidCastException or UnauthorizedAccessException) { /* ses hizmeti yeniden başlıyor olabilir */ }
        finally { Interlocked.Exchange(ref _busy, 0); }
    }

    static HashSet<uint> MicrophoneProcesses()
    {
        var found = new HashSet<uint>();
        using var devices = new MMDeviceEnumerator();
        foreach (var device in devices.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
            using (device)
            {
                var sessions = device.AudioSessionManager.Sessions;
                for (int i = 0; i < sessions.Count; i++)
                    using (var session = sessions[i])
                        if (session.State == AudioSessionState.AudioSessionStateActive) found.Add(session.GetProcessID);
            }
        return found;
    }

    static List<string> Names(IEnumerable<uint> processes)
    {
        var names = new List<string>();
        foreach (var id in processes.Where(p => p != 0))
        {
            try
            {
                using var process = Process.GetProcessById((int)id);
                names.Add(process.ProcessName);
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception) { /* kapanmış */ }
        }
        names.Sort(StringComparer.OrdinalIgnoreCase);
        return names;
    }

    public void Dispose()
    {
        _disposed = true;
        _timer?.Dispose();
        // İzleyici zamanlayıcının iş parçacığında kuruldu; arayüz iş parçacığından durdurulamaz.
        System.Threading.Tasks.Task.Run(_camera.Dispose);
    }

    /// <summary>Kamera açıldıkça ve kapandıkça Windows'un gönderdiği raporları tutar. İzleyici kurulamazsa kamera noktası çıkmaz.</summary>
    [ClassInterface(ClassInterfaceType.None)]
    sealed class CameraMonitor : IReportCallback, IDisposable
    {
        volatile uint[] _streaming = [];
        IActivityMonitor? _monitor;
        readonly object _gate = new();
        bool _tried;

        public void EnsureStarted()
        {
            lock (_gate) Start();
        }

        void Start()
        {
            if (_tried) return;
            _tried = true;
            try
            {
                if (MFStartup(0x20070, 0) < 0 || MFCreateSensorActivityMonitor(this, out var monitor) < 0) return;
                if (monitor.Start() >= 0) _monitor = monitor;
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or COMException or InvalidCastException) { }
        }

        public uint[] Processes() => _streaming;

        // Rapor o anki durumun tamamıdır: açık kamera kalmayınca boş gelir.
        public int OnActivitiesReport(IActivitiesReport report)
        {
            try
            {
                if (report.GetCount(out uint cameras) < 0) return 0;
                var users = new HashSet<uint>();
                for (uint i = 0; i < cameras; i++)
                {
                    if (report.GetActivityReport(i, out var camera) < 0 || camera.GetProcessCount(out uint count) < 0) continue;
                    for (uint p = 0; p < count; p++)
                        if (camera.GetProcessActivity(p, out var use) >= 0 && use.GetStreamingState(out int on) >= 0 && on != 0
                            && use.GetProcessId(out uint id) >= 0) users.Add(id);
                }
                _streaming = users.ToArray();
            }
            catch (Exception e) when (e is COMException or InvalidCastException) { }
            return 0;
        }

        public void Dispose()
        {
            lock (_gate)
            {
                _tried = true; // kapandıktan sonra gelen son tur yeniden kurmasın
                try { _monitor?.Stop(); }
                catch (COMException) { }
                _monitor = null;
            }
        }
    }

    [DllImport("mfplat.dll")] static extern int MFStartup(int version, int flags);
    [DllImport("mfsensorgroup.dll")]
    static extern int MFCreateSensorActivityMonitor(IReportCallback callback, out IActivityMonitor monitor);

    // mfidl.h: yöntem sırası sanal tablo sırasıdır, değiştirme.
    [ComImport, Guid("D0CEF145-B3F4-4340-A2E5-7A5080CA05CB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IActivityMonitor
    {
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
    }

    [ComImport, ComVisible(true), Guid("DE5072EE-DBE3-46DC-8A87-B6F631194751"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IReportCallback
    {
        [PreserveSig] int OnActivitiesReport(IActivitiesReport report);
    }

    [ComImport, Guid("683F7A5E-4A19-43CD-B1A9-DBF4AB3F7777"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IActivitiesReport
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetActivityReport(uint index, out IActivityReport report);
        [PreserveSig] int GetActivityReportByDeviceName([MarshalAs(UnmanagedType.LPWStr)] string name, out IActivityReport report);
    }

    [ComImport, Guid("3E8C4BE1-A8C2-4528-90DE-2851BDE5FEAD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IActivityReport
    {
        [PreserveSig] int GetFriendlyName([Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] char[] name, uint size, ref uint written);
        [PreserveSig] int GetSymbolicLink([Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] char[] link, uint size, ref uint written);
        [PreserveSig] int GetProcessCount(out uint count);
        [PreserveSig] int GetProcessActivity(uint index, out IProcessActivity activity);
    }

    [ComImport, Guid("39DC7F4A-B141-4719-813C-A7F46162A2B8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IProcessActivity
    {
        [PreserveSig] int GetProcessId(out uint id);
        [PreserveSig] int GetStreamingState(out int streaming);
    }
}
