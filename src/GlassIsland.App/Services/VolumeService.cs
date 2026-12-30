using System;
using System.Threading.Tasks;
using GlassIsland.Core;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace GlassIsland.App.Services;

/// <summary>Varsayılan hoparlörün ses düzeyi değişince adada çubuk gösterir.</summary>
internal sealed class VolumeService : IDisposable, IMMNotificationClient
{
    readonly IslandWindow _window;
    readonly Action _onVolumeChanged;
    MMDeviceEnumerator? _enumerator;
    MMDevice? _device;
    // Windows'un ses hizmeti takılırsa bu çağrılar dönmez; arayüzde değil, burada sırayla çalışırlar.
    Task _work = Task.CompletedTask;
    readonly object _gate = new();

    void Queue(Action work)
    {
        lock (_gate) _work = _work.ContinueWith(_ => work(), TaskScheduler.Default);
    }

    public VolumeService(IslandWindow window, Action onVolumeChanged)
    {
        _window = window;
        _onVolumeChanged = onVolumeChanged;
    }

    public void Start() => Queue(Register);

    void Register()
    {
        try
        {
            _enumerator = new MMDeviceEnumerator();
            _enumerator.RegisterEndpointNotificationCallback(this);
            AttachDefault();
        }
        catch { /* ses aygıtı yok */ }
    }

    void AttachDefault()
    {
        Detach();
        try
        {
            _device = _enumerator?.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            if (_device != null) _device.AudioEndpointVolume.OnVolumeNotification += OnVolume;
        }
        catch { _device = null; }
    }

    void Detach()
    {
        if (_device == null) return;
        try { _device.AudioEndpointVolume.OnVolumeNotification -= OnVolume; } catch { }
        _device.Dispose();
        _device = null;
    }

    void OnVolume(AudioVolumeNotificationData data)
    {
        double value = data.Muted ? 0 : data.MasterVolume;
        _window.Dispatcher.BeginInvoke(() =>
        {
            _window.Machine.ShowLevel(LevelKind.Volume, value, DateTime.UtcNow);
            _window.Refresh();
            _onVolumeChanged();
        });
    }

    public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
    {
        if (flow == DataFlow.Render && role == Role.Multimedia)
            Queue(AttachDefault);
    }

    public void OnDeviceStateChanged(string deviceId, DeviceState newState) { }
    public void OnDeviceAdded(string pwstrDeviceId) { }
    public void OnDeviceRemoved(string deviceId) { }
    public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) { }

    public void Dispose() => Queue(Release);

    void Release()
    {
        Detach();
        try { _enumerator?.UnregisterEndpointNotificationCallback(this); } catch { }
        _enumerator?.Dispose();
    }
}
