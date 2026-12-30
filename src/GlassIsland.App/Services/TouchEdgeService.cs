using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Interop;
using System.Windows.Threading;
using GlassIsland.App.Notch;
using GlassIsland.Core;

namespace GlassIsland.App.Services;

/// <summary>Dokunmatik yüzey kenar hareketleriyle ses, parlaklık, sarma, duraklatma ve sessize alma.</summary>
internal sealed class TouchEdgeService : IDisposable
{
    const int WmInput = 0x00FF;
    const uint RidInput = 0x10000003;
    const uint RidiPreparsedData = 0x20000005;
    const uint RidevRemove = 0x00000001;
    const uint RidevInputSink = 0x00000100;
    const int RimTypeHid = 2;
    const uint HidpStatusSuccess = 0x00110000;
    const int WhMouseLl = 14;
    const int WmMouseMove = 0x0200;
    const int WmLButtonDown = 0x0201;
    const int WmLButtonUp = 0x0202;
    const double SlideFactor = 1.2;

    static readonly int RawHeaderSize = Marshal.SizeOf<RawInputHeader>();

    readonly IslandWindow _window;
    readonly Dictionary<nint, TouchDevice?> _devices = new();
    readonly ushort[] _usageBuffer = new ushort[32];
    readonly object _brightnessLock = new();

    Thread? _thread;
    Dispatcher? _worker;
    HwndSource? _source;
    DispatcherTimer? _idleTimer;
    DispatcherTimer? _swallowTimer;
    HookProc? _mouseCallback;
    nint _mouseHook;
    nint _rawBuffer;
    int _rawCapacity;
    bool _started;
    bool _registered;
    int _disposedFlag;
    volatile bool _disposed;
    volatile bool _hasMedia;

    // İşçi iş parçacığı durumu
    bool _holding;
    bool _physicalPressed;
    bool _swallowPendingDown;
    bool _swallowPendingUp;
    long _swallowUntil;
    long _swallowUpUntil;
    double? _volumeLevel;
    int _lastVolumeSent;

    // Parlaklık arka plan durumu (_brightnessLock ile korunur)
    int _brightnessGen;
    bool _brightnessActive;
    bool _brightnessLoaded;
    double _brightnessPendingDelta;
    double _brightnessLevel;
    int _brightnessLastSent = -1;
    int? _brightnessWanted;
    bool _brightnessLoopRunning;

    // Sarma durumu (yalnızca UI iş parçacığında okunur/yazılır)
    MediaTimeline? _seekTimeline;
    TimeSpan _seekTarget;
    long _seekLastSentMs;
    bool _seekSent;

    readonly AppSettings _settings;

    public TouchEdgeService(IslandWindow window, AppSettings settings) => (_window, _settings) = (window, settings);

    public void Start()
    {
        if (_disposed || _started) return;
        _started = true;
        RefreshHasMedia();

        using var ready = new ManualResetEventSlim();
        bool ok = false;
        var thread = new Thread(() =>
        {
            try
            {
                _worker = Dispatcher.CurrentDispatcher;
                _mouseCallback = OnMouse;
                _idleTimer = new DispatcherTimer(DispatcherPriority.Normal, _worker) { Interval = TimeSpan.FromMilliseconds(700) };
                _idleTimer.Tick += (_, _) => OnIdleTimeout();
                _swallowTimer = new DispatcherTimer(DispatcherPriority.Normal, _worker) { Interval = TimeSpan.FromMilliseconds(350) };
                _swallowTimer.Tick += (_, _) => OnSwallowTimeout();

                var parameters = new HwndSourceParameters("GlassIsland.TouchEdges")
                {
                    ParentWindow = new IntPtr(-3),
                    Width = 0,
                    Height = 0,
                    WindowStyle = 0,
                };
                _source = new HwndSource(parameters);
                _source.AddHook(WndProc);

                var device = new RawInputDevice
                {
                    UsagePage = 0x0D,
                    Usage = 0x05,
                    Flags = RidevInputSink,
                    Target = _source.Handle,
                };
                _registered = RegisterRawInputDevices(ref device, 1, (uint)Marshal.SizeOf<RawInputDevice>());
                ok = true;
            }
            catch
            {
                /* dokunmatik aygıt ya da pencere kurulamadı */
                try { _source?.RemoveHook(WndProc); } catch { }
                try { _source?.Dispose(); } catch { }
                _source = null;
                _worker = null;
            }
            finally { ready.Set(); }

            if (ok) Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = "GlassIsland.TouchEdges",
        };
        thread.SetApartmentState(ApartmentState.STA);
        _thread = thread;
        thread.Start();
        ready.Wait();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposedFlag, 1) != 0) return;
        _disposed = true;
        var worker = _worker;
        var thread = _thread;
        if (worker != null)
        {
            try
            {
                if (worker.CheckAccess()) CleanupOnWorker();
                else worker.Invoke(CleanupOnWorker);
            }
            catch { /* dağıtıcı zaten kapanmış olabilir */ }
        }
        if (thread != null && Thread.CurrentThread != thread)
        {
            try { thread.Join(500); } catch { }
        }
        _worker = null;
        _thread = null;
    }

    void CleanupOnWorker()
    {
        _idleTimer?.Stop();
        _swallowTimer?.Stop();
        if (_registered)
        {
            _registered = false;
            var remove = new RawInputDevice
            {
                UsagePage = 0x0D,
                Usage = 0x05,
                Flags = RidevRemove,
                Target = 0,
            };
            try { RegisterRawInputDevices(ref remove, 1, (uint)Marshal.SizeOf<RawInputDevice>()); } catch { }
        }
        UninstallHook();
        foreach (var device in _devices.Values)
            device?.Dispose();
        _devices.Clear();
        if (_rawBuffer != 0)
        {
            Marshal.FreeHGlobal(_rawBuffer);
            _rawBuffer = 0;
            _rawCapacity = 0;
        }
        if (_source != null)
        {
            try { _source.RemoveHook(WndProc); } catch { }
            try { _source.Dispose(); } catch { }
            _source = null;
        }
        Dispatcher.CurrentDispatcher.BeginInvokeShutdown(DispatcherPriority.Send);
    }

    // ---------- Ham giriş ve HID çözümleme ----------

    nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WmInput && !_disposed)
            HandleRawInput(lParam);
        return 0;
    }

    void HandleRawInput(nint rawInput)
    {
        uint size = 0;
        if (GetRawInputData(rawInput, RidInput, 0, ref size, (uint)RawHeaderSize) == uint.MaxValue) return;
        if (size < (uint)(RawHeaderSize + 8)) return;

        if ((int)size > _rawCapacity)
        {
            int nextCap = Math.Max((int)size, Math.Max(256, _rawCapacity * 2));
            nint next = Marshal.AllocHGlobal(nextCap);
            if (_rawBuffer != 0) Marshal.FreeHGlobal(_rawBuffer);
            _rawBuffer = next;
            _rawCapacity = nextCap;
        }

        uint bytes = GetRawInputData(rawInput, RidInput, _rawBuffer, ref size, (uint)RawHeaderSize);
        if (bytes == uint.MaxValue || bytes < (uint)(RawHeaderSize + 8)) return;

        int type = Marshal.ReadInt32(_rawBuffer, 0);
        if (type != RimTypeHid) return;

        nint hDevice = Marshal.ReadIntPtr(_rawBuffer, 8);
        if (hDevice == 0) return;

        int sizeHid = Marshal.ReadInt32(_rawBuffer, RawHeaderSize);
        int count = Marshal.ReadInt32(_rawBuffer, RawHeaderSize + 4);
        if (sizeHid <= 0 || count <= 0) return;
        if ((long)RawHeaderSize + 8 + (long)sizeHid * count > bytes) return;

        if (!_devices.TryGetValue(hDevice, out var device))
        {
            device = TryOpenDevice(hDevice);
            _devices[hDevice] = device;
        }
        if (device == null) return;

        nint basePtr = _rawBuffer + RawHeaderSize + 8;
        for (int i = 0; i < count; i++)
            HandleHidReport(device, basePtr + i * sizeHid, sizeHid);
    }

    TouchDevice? TryOpenDevice(nint hDevice)
    {
        uint size = 0;
        if (GetRawInputDeviceInfoW(hDevice, RidiPreparsedData, 0, ref size) == uint.MaxValue || size == 0)
            return null;

        nint preparsed = Marshal.AllocHGlobal((int)size);
        bool owned = false;
        try
        {
            if (GetRawInputDeviceInfoW(hDevice, RidiPreparsedData, preparsed, ref size) == uint.MaxValue)
                return null;
            if (HidP_GetCaps(preparsed, out var caps) != HidpStatusSuccess || caps.NumberInputValueCaps == 0)
                return null;
            if (caps.UsagePage != 0x0D || caps.Usage != 0x05)
                return null;

            ushort capCount = caps.NumberInputValueCaps;
            var valueCaps = new HidpValueCaps[capCount];
            if (HidP_GetValueCaps(0, valueCaps, ref capCount, preparsed) != HidpStatusSuccess)
                return null;

            byte reportId = 0;
            ushort contactCountLink = 0;
            bool hasContactCount = false;
            for (int i = 0; i < capCount; i++)
            {
                var c = valueCaps[i];
                if (c.UsagePage == 0x0D && c.Usage == 0x54)
                {
                    reportId = c.ReportID;
                    contactCountLink = c.LinkCollection;
                    hasContactCount = true;
                    break;
                }
            }

            if (!hasContactCount)
            {
                for (int i = 0; i < capCount; i++)
                {
                    var c = valueCaps[i];
                    if (c.UsagePage == 0x01 && c.Usage == 0x30 && c.LogicalMax > 0)
                    {
                        reportId = c.ReportID;
                        if (c.LinkCollection != 0) break;
                    }
                }
            }

            var xCaps = new Dictionary<ushort, HidpValueCaps>();
            var yCaps = new Dictionary<ushort, HidpValueCaps>();
            for (int i = 0; i < capCount; i++)
            {
                var c = valueCaps[i];
                if (c.ReportID != reportId || c.UsagePage != 0x01 || c.LogicalMax <= 0) continue;
                if (c.Usage == 0x30) xCaps.TryAdd(c.LinkCollection, c);
                else if (c.Usage == 0x31) yCaps.TryAdd(c.LinkCollection, c);
            }

            if (xCaps.Count == 0) return null;

            var links = new List<ushort>(xCaps.Keys);
            links.Sort();

            // Fiziksel boyut 0.01 mm biriminde; aralık dışındaysa 105 x 65 mm varsay.
            double width = 0, height = 0;
            foreach (ushort link in links)
            {
                if (!yCaps.TryGetValue(link, out var yc)) continue;
                var xc = xCaps[link];
                width = xc.PhysicalMax > 0 ? xc.PhysicalMax / 100.0 : 0;
                height = yc.PhysicalMax > 0 ? yc.PhysicalMax / 100.0 : 0;
                break;
            }
            if (width < 40 || width > 250 || height <= 0)
            {
                width = 105;
                height = 65;
            }

            var fingers = new List<FingerSlot>(links.Count);
            foreach (ushort link in links)
            {
                if (!yCaps.TryGetValue(link, out var yc)) continue;
                var xc = xCaps[link];
                fingers.Add(new FingerSlot(link, width / xc.LogicalMax, height / yc.LogicalMax));
            }
            if (fingers.Count == 0) return null;

            owned = true;
            return new TouchDevice(preparsed, reportId, contactCountLink, fingers.ToArray(), new TouchEdgeTracker(width, height, _settings.UsesTouch));
        }
        finally
        {
            if (!owned) Marshal.FreeHGlobal(preparsed);
        }
    }

    void HandleHidReport(TouchDevice device, nint report, int reportLength)
    {
        if (reportLength <= 0) return;
        if (device.ReportId != 0 && Marshal.ReadByte(report, 0) != device.ReportId) return;

        uint len = (uint)reportLength;
        int contactCount = HidP_GetUsageValue(0, 0x0D, device.ContactCountLink, 0x54, out uint cc, device.Preparsed, report, len) == HidpStatusSuccess
            ? (int)cc : 0;
        bool pressed = ReadPhysicalButton(device.Preparsed, report, len);
        _physicalPressed = pressed;

        long now = Environment.TickCount64;
        var fingers = device.Fingers;
        if (fingers.Length == 1)
        {
            ReadFinger(device, fingers[0], report, len, out var contact, out bool touching);
            var frame = device.Assembler.Add(contactCount, contact, touching);
            if (frame != null) ProcessFrame(device, frame, pressed, now);
            return;
        }

        // Çok parmaklı rapor: yalnızca ilk `contactCount` koleksiyon geçerli.
        if (contactCount > 0) device.Remaining = contactCount;
        int valid = Math.Min(device.Remaining, fingers.Length);
        for (int i = 0; i < valid; i++)
        {
            ReadFinger(device, fingers[i], report, len, out var contact, out bool touching);
            device.Remaining--;
            var frame = device.Assembler.Add(i == 0 ? contactCount : 0, contact, touching);
            if (frame != null) ProcessFrame(device, frame, pressed, now);
        }
    }

    bool ReadPhysicalButton(nint preparsed, nint report, uint reportLen)
    {
        uint count = (uint)_usageBuffer.Length;
        if (HidP_GetUsages(0, 0x09, 0, _usageBuffer, ref count, preparsed, report, reportLen) != HidpStatusSuccess)
            return false;
        for (int i = 0; i < count; i++)
            if (_usageBuffer[i] == 1) return true;
        return false;
    }

    void ReadFinger(TouchDevice device, FingerSlot slot, nint report, uint reportLen, out TouchContact contact, out bool touching)
    {
        touching = false;
        bool confident = false;
        uint count = (uint)_usageBuffer.Length;
        if (HidP_GetUsages(0, 0x0D, slot.Link, _usageBuffer, ref count, device.Preparsed, report, reportLen) == HidpStatusSuccess)
        {
            for (int i = 0; i < count; i++)
            {
                ushort u = _usageBuffer[i];
                if (u == 0x42) touching = true;
                else if (u == 0x47) confident = true;
            }
        }
        if (HidP_GetUsageValue(0, 0x0D, slot.Link, 0x51, out uint id, device.Preparsed, report, reportLen) != HidpStatusSuccess)
            HidP_GetUsageValue(0, 0x0D, 0, 0x51, out id, device.Preparsed, report, reportLen);
        HidP_GetUsageValue(0, 0x01, slot.Link, 0x30, out uint x, device.Preparsed, report, reportLen);
        HidP_GetUsageValue(0, 0x01, slot.Link, 0x31, out uint y, device.Preparsed, report, reportLen);
        contact = new TouchContact((int)id, x * slot.XScale, y * slot.YScale, confident);
    }

    void ProcessFrame(TouchDevice device, IReadOnlyList<TouchContact> frame, bool pressed, long nowMs)
    {
        bool wasHolding = device.Tracker.Holding;
        var ev = device.Tracker.Feed(frame, pressed, nowMs);
        bool isHolding = device.Tracker.Holding;

        if (isHolding && !wasHolding)
            RefreshHasMedia();

        if (isHolding)
        {
            _idleTimer!.Stop();
            _idleTimer.Start();
        }
        else if (wasHolding)
        {
            _idleTimer!.Stop();
        }

        bool actedTap = ev is { } e && HandleEvent(e);
        _holding = AnyHolding();
        if (actedTap) ArmTapSwallow();
        else SyncHook();
    }

    bool AnyHolding()
    {
        foreach (var device in _devices.Values)
            if (device != null && device.Tracker.Holding) return true;
        return false;
    }

    void OnIdleTimeout()
    {
        _idleTimer?.Stop();
        foreach (var device in _devices.Values)
        {
            if (device == null) continue;
            device.Tracker.Reset();
            device.Remaining = 0;
        }
        _volumeLevel = null;
        lock (_brightnessLock) _brightnessActive = false;
        _window.Dispatcher.BeginInvoke(() => _seekTimeline = null);
        _holding = false;
        SyncHook();
    }

    // ---------- Fare kancası ve dokunma tıklaması yutma ----------

    void InstallHook()
    {
        if (_mouseHook != 0 || _disposed || _mouseCallback == null) return;
        _mouseHook = SetWindowsHookExW(WhMouseLl, _mouseCallback, GetModuleHandleW(null), 0);
    }

    void UninstallHook()
    {
        if (_mouseHook == 0) return;
        UnhookWindowsHookEx(_mouseHook);
        _mouseHook = 0;
    }

    void SyncHook()
    {
        if (_holding || _swallowPendingDown || _swallowPendingUp) InstallHook();
        else UninstallHook();
    }

    void ArmTapSwallow()
    {
        _swallowPendingDown = true;
        _swallowPendingUp = false;
        _swallowUntil = Environment.TickCount64 + 350;
        InstallHook();
        _swallowTimer!.Stop();
        _swallowTimer.Start();
    }

    void OnSwallowTimeout()
    {
        _swallowPendingDown = false;
        _swallowUntil = 0;
        if (_swallowPendingUp && Environment.TickCount64 < _swallowUpUntil) return;
        _swallowPendingUp = false;
        _swallowTimer?.Stop();
        SyncHook();
    }

    void FinishSwallow()
    {
        if (_swallowPendingDown || _swallowPendingUp) return;
        _swallowTimer?.Stop();
        SyncHook();
    }

    nint OnMouse(int code, nint message, nint data)
    {
        if (code >= 0)
        {
            int msg = (int)message;
            if (msg == WmMouseMove)
            {
                if (_holding) return 1;
            }
            else if (msg == WmLButtonDown)
            {
                if (_swallowPendingDown && !_physicalPressed && Environment.TickCount64 <= _swallowUntil)
                {
                    _swallowPendingDown = false;
                    _swallowPendingUp = true;
                    _swallowUpUntil = Environment.TickCount64 + 500;
                    return 1;
                }
            }
            else if (msg == WmLButtonUp)
            {
                if (_swallowPendingUp)
                {
                    _swallowPendingUp = false;
                    _swallowUntil = 0;
                    _worker?.BeginInvoke(FinishSwallow);
                    return 1;
                }
            }
        }
        return CallNextHookEx(0, code, message, data);
    }

    // ---------- Eylemler ----------

    /// <summary>İşlenen bir dokunma (Tap) ise true döner; tık yutulur.</summary>
    bool HandleEvent(TouchEdgeEvent e)
    {
        switch (e.Action)
        {
            case TouchEdgeAction.Volume:
                HandleVolume(e.Phase, e.Delta);
                return false;
            case TouchEdgeAction.Brightness:
                HandleBrightness(e.Phase, e.Delta);
                return false;
            case TouchEdgeAction.Seek:
                HandleSeek(e.Phase, e.Delta);
                return false;
            case TouchEdgeAction.PlayPause when e.Phase == TouchEdgePhase.Tap:
                if (!_hasMedia) return false;
                _window.Dispatcher.BeginInvoke(() =>
                {
                    if (!_disposed && _window.Machine.Media != null)
                        _window.RequestPlayPause();
                });
                return true;
            case TouchEdgeAction.Mute when e.Phase == TouchEdgePhase.Tap:
                Task.Run(SystemControls.ToggleMute); // bu iş parçacığı fareyi de dinler; ses hizmeti takılırsa donmasın
                return true;
            case TouchEdgeAction.Mute when e.Phase == TouchEdgePhase.FirstTap:
                return true;
            default:
                return false;
        }
    }

    void RefreshHasMedia()
    {
        if (_disposed) return;
        _window.Dispatcher.BeginInvoke(() => _hasMedia = _window.Machine.Media != null);
    }

    void HandleVolume(TouchEdgePhase phase, double delta)
    {
        switch (phase)
        {
            case TouchEdgePhase.Start:
                var read = Task.Run(SystemControls.GetVolume);
                int? current = read.Wait(250) ? read.Result : null;
                if (current is { } level)
                {
                    _volumeLevel = level;
                    _lastVolumeSent = level;
                }
                else
                {
                    _volumeLevel = null;
                }
                break;
            case TouchEdgePhase.Move:
                if (_volumeLevel is not { } v) return;
                double next = Math.Clamp(v + delta * 100.0 * SlideFactor, 0.0, 100.0);
                _volumeLevel = next;
                int rounded = (int)Math.Round(next);
                if (rounded != _lastVolumeSent)
                {
                    _lastVolumeSent = rounded;
                    if (!Task.Run(() => SystemControls.SetVolume(rounded)).Wait(250)) _volumeLevel = null;
                }
                break;
            case TouchEdgePhase.End:
                _volumeLevel = null;
                break;
        }
    }

    void HandleBrightness(TouchEdgePhase phase, double delta)
    {
        switch (phase)
        {
            case TouchEdgePhase.Start:
                int gen;
                lock (_brightnessLock)
                {
                    gen = ++_brightnessGen;
                    _brightnessActive = true;
                    _brightnessLoaded = false;
                    _brightnessPendingDelta = 0;
                    _brightnessLastSent = -1;
                }
                _ = Task.Run(() => LoadBrightness(gen));
                break;

            case TouchEdgePhase.Move:
                double? show = null;
                bool startLoop = false;
                lock (_brightnessLock)
                {
                    if (!_brightnessActive) return;
                    double step = delta * 100.0 * SlideFactor;
                    if (!_brightnessLoaded)
                    {
                        _brightnessPendingDelta += step;
                        return;
                    }
                    _brightnessLevel = Math.Clamp(_brightnessLevel + step, 0.0, 100.0);
                    show = _brightnessLevel / 100.0;
                    int rounded = (int)Math.Round(_brightnessLevel);
                    if (rounded != _brightnessLastSent || _brightnessWanted != null)
                    {
                        _brightnessWanted = rounded;
                        if (!_brightnessLoopRunning)
                        {
                            _brightnessLoopRunning = true;
                            startLoop = true;
                        }
                    }
                }
                if (show is { } value) ShowIslandLevel(LevelKind.Brightness, value, null);
                if (startLoop) _ = Task.Run(RunBrightnessLoop);
                break;

            case TouchEdgePhase.End:
                lock (_brightnessLock) _brightnessActive = false;
                break;
        }
    }

    void LoadBrightness(int gen)
    {
        if (_disposed) return;
        int? current = SystemControls.GetBrightness();
        double? show = null;
        bool startLoop = false;
        lock (_brightnessLock)
        {
            if (_disposed || gen != _brightnessGen) return;
            if (current is not { } start)
            {
                _brightnessActive = false;
                return;
            }
            _brightnessLoaded = true;
            double level = Math.Clamp(start + _brightnessPendingDelta, 0.0, 100.0);
            _brightnessLevel = level;
            _brightnessLastSent = start;
            if (_brightnessPendingDelta != 0)
            {
                show = level / 100.0;
                int rounded = (int)Math.Round(level);
                if (rounded != _brightnessLastSent || _brightnessWanted != null)
                {
                    _brightnessWanted = rounded;
                    if (!_brightnessLoopRunning)
                    {
                        _brightnessLoopRunning = true;
                        startLoop = true;
                    }
                }
            }
        }
        if (show is { } value) ShowIslandLevel(LevelKind.Brightness, value, null);
        if (startLoop) RunBrightnessLoop();
    }

    void RunBrightnessLoop()
    {
        while (true)
        {
            int target;
            lock (_brightnessLock)
            {
                if (_disposed || _brightnessWanted is not { } wanted)
                {
                    _brightnessLoopRunning = false;
                    return;
                }
                _brightnessWanted = null;
                if (wanted == _brightnessLastSent) continue;
                _brightnessLastSent = wanted;
                target = wanted;
            }
            SystemControls.SetBrightness(target);
        }
    }

    void HandleSeek(TouchEdgePhase phase, double delta)
    {
        switch (phase)
        {
            case TouchEdgePhase.Start:
                _window.Dispatcher.BeginInvoke(StartSeekOnUi);
                break;
            case TouchEdgePhase.Move:
                long nowMs = Environment.TickCount64;
                _window.Dispatcher.BeginInvoke(() => MoveSeekOnUi(delta, nowMs));
                break;
            case TouchEdgePhase.End:
                _window.Dispatcher.BeginInvoke(EndSeekOnUi);
                break;
        }
    }

    void StartSeekOnUi()
    {
        if (_disposed) return;
        var tl = _window.ReadTimeline?.Invoke();
        if (tl is { } timeline && timeline.Duration > TimeSpan.Zero)
        {
            _seekTimeline = timeline;
            _seekTarget = timeline.Position < TimeSpan.Zero
                ? TimeSpan.Zero
                : timeline.Position > timeline.Duration ? timeline.Duration : timeline.Position;
            _seekSent = false;
            _seekLastSentMs = 0;
        }
        else
        {
            _seekTimeline = null;
        }
    }

    void MoveSeekOnUi(double delta, long nowMs)
    {
        if (_disposed || _seekTimeline is not { } tl || tl.Duration <= TimeSpan.Zero) return;
        double spanSeconds = Math.Min(tl.Duration.TotalSeconds, 600.0);
        double nextSec = Math.Clamp(_seekTarget.TotalSeconds + delta * spanSeconds, 0.0, tl.Duration.TotalSeconds);
        _seekTarget = TimeSpan.FromSeconds(nextSec);

        double ratio = _seekTarget.TotalSeconds / tl.Duration.TotalSeconds;
        _window.Machine.ShowLevel(LevelKind.Seek, ratio, DateTime.UtcNow, FormatSeekTime(_seekTarget));
        _window.Refresh();

        if (!_seekSent || nowMs - _seekLastSentMs >= 200)
        {
            _seekSent = true;
            _seekLastSentMs = nowMs;
            _window.RequestSeek(_seekTarget);
        }
    }

    void EndSeekOnUi()
    {
        if (_disposed || _seekTimeline == null) return;
        var target = _seekTarget;
        _seekTimeline = null;
        _window.RequestSeek(target);
    }

    void ShowIslandLevel(LevelKind kind, double value, string? text)
    {
        if (_disposed) return;
        _window.Dispatcher.BeginInvoke(() =>
        {
            if (_disposed) return;
            _window.Machine.ShowLevel(kind, value, DateTime.UtcNow, text);
            _window.Refresh();
        });
    }

    static string FormatSeekTime(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        return t.TotalHours >= 1
            ? string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds)
            : string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}", (int)t.TotalMinutes, t.Seconds);
    }

    // ---------- Aygıt önbelleği ve Win32 / HID çağrıları ----------

    readonly record struct FingerSlot(ushort Link, double XScale, double YScale);

    sealed class TouchDevice : IDisposable
    {
        public nint Preparsed { get; private set; }
        public byte ReportId { get; }
        public ushort ContactCountLink { get; }
        public FingerSlot[] Fingers { get; }
        public TouchFrameAssembler Assembler { get; } = new();
        public TouchEdgeTracker Tracker { get; }
        public int Remaining;

        public TouchDevice(nint preparsed, byte reportId, ushort contactCountLink, FingerSlot[] fingers, TouchEdgeTracker tracker)
        {
            Preparsed = preparsed;
            ReportId = reportId;
            ContactCountLink = contactCountLink;
            Fingers = fingers;
            Tracker = tracker;
        }

        public void Dispose()
        {
            if (Preparsed == 0) return;
            Marshal.FreeHGlobal(Preparsed);
            Preparsed = 0;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct RawInputDevice
    {
        public ushort UsagePage;
        public ushort Usage;
        public uint Flags;
        public nint Target;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct RawInputHeader
    {
        public uint Type;
        public uint Size;
        public nint Device;
        public nint WParam;
    }

    [StructLayout(LayoutKind.Explicit, Size = 64)]
    struct HidpCaps
    {
        [FieldOffset(0)] public ushort Usage;
        [FieldOffset(2)] public ushort UsagePage;
        [FieldOffset(4)] public ushort InputReportByteLength;
        [FieldOffset(48)] public ushort NumberInputValueCaps;
    }

    [StructLayout(LayoutKind.Explicit, Size = 72)]
    struct HidpValueCaps
    {
        [FieldOffset(0)] public ushort UsagePage;
        [FieldOffset(2)] public byte ReportID;
        [FieldOffset(6)] public ushort LinkCollection;
        [FieldOffset(40)] public int LogicalMin;
        [FieldOffset(44)] public int LogicalMax;
        [FieldOffset(48)] public int PhysicalMin;
        [FieldOffset(52)] public int PhysicalMax;
        [FieldOffset(56)] public ushort Usage;
    }

    delegate nint HookProc(int code, nint message, nint data);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool RegisterRawInputDevices(ref RawInputDevice device, uint count, uint size);

    [DllImport("user32.dll")]
    static extern uint GetRawInputData(nint hRawInput, uint uiCommand, nint pData, ref uint pcbSize, uint cbSizeHeader);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern uint GetRawInputDeviceInfoW(nint hDevice, uint uiCommand, nint pData, ref uint pcbSize);

    [DllImport("hid.dll")]
    static extern uint HidP_GetCaps(nint preparsedData, out HidpCaps capabilities);

    [DllImport("hid.dll")]
    static extern uint HidP_GetValueCaps(int reportType, [Out] HidpValueCaps[] valueCaps, ref ushort valueCapsLength, nint preparsedData);

    [DllImport("hid.dll")]
    static extern uint HidP_GetUsageValue(int reportType, ushort usagePage, ushort linkCollection, ushort usage, out uint usageValue, nint preparsedData, nint report, uint reportLength);

    [DllImport("hid.dll")]
    static extern uint HidP_GetUsages(int reportType, ushort usagePage, ushort linkCollection, [Out] ushort[] usageList, ref uint usageLength, nint preparsedData, nint report, uint reportLength);

    [DllImport("user32.dll")]
    static extern nint SetWindowsHookExW(int idHook, HookProc lpfn, nint hMod, uint dwThreadId);

    [DllImport("user32.dll")]
    static extern bool UnhookWindowsHookEx(nint hhk);

    [DllImport("user32.dll")]
    static extern nint CallNextHookEx(nint hhk, int nCode, nint wParam, nint lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern nint GetModuleHandleW(string? lpModuleName);
}
