using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using GlassIsland.App.Native;
using GlassIsland.Core;

namespace GlassIsland.App.Dock;

// The primary dock owns the shared backend, taskbar state and recovery process.
// Additional docks own only their window and their individual appbar reservation.
internal sealed class DockDisplays : IDisposable
{
    readonly Dictionary<nint, (DockWindow Window, DockBar Bar)> _others = new();
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly IDockBackend _backend;
    readonly Action _options, _search;
    readonly Action<FrameworkElement> _start;
    readonly Action<FrameworkElement> _oda;
    OdaState _odaState = new(false, 0);
    AppSettings _settings;

    internal DockDisplays(AppSettings settings, IDockBackend backend, Action options,
        Action search, Action<FrameworkElement> start, Action<FrameworkElement> oda)
    {
        _backend = backend;
        _options = options;
        _search = search;
        _start = start;
        _oda = oda;
        _settings = settings;
        _timer.Tick += (_, _) => Sync();
        Apply(settings);
    }

    internal FrameworkElement? StartAtCursor()
    {
        var monitor = Win32.MonitorFromPoint(System.Windows.Forms.Cursor.Position, 2);
        return _others.TryGetValue(monitor, out var dock) && dock.Window.IsVisible ? dock.Window.StartAnchor : null;
    }

    internal bool Covers(nint monitor) =>
        _others.TryGetValue(monitor, out var dock) && dock.Bar.Registered;

    internal void SetAiStatuses(IReadOnlyDictionary<string, AiState> states)
    {
        foreach (var pair in _others.Values) pair.Window.SetAiStatuses(states);
    }

    internal void SetOdaState(OdaState state)
    {
        _odaState = state;
        foreach (var pair in _others.Values) pair.Window.SetOdaState(state);
    }

    internal void Apply(AppSettings settings)
    {
        _settings = settings;
        if (!settings.Dock)
        {
            Clear();
            return;
        }
        foreach (var pair in _others.Values) pair.Window.ApplySettings(settings);
        _timer.Start();
        Sync();
    }

    void Sync()
    {
        var screens = new HashSet<nint>();
        if (!EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            var info = new Win32.MONITORINFO { cbSize = (uint)Marshal.SizeOf<Win32.MONITORINFO>() };
            if (Win32.GetMonitorInfo(monitor, ref info) && (info.dwFlags & 1) == 0)
                screens.Add(monitor);
            return true;
        }, 0)) return;

        foreach (var id in _others.Keys.Except(screens).ToArray()) Remove(id);
        foreach (var id in screens)
        {
            if (_others.TryGetValue(id, out var existing))
            {
                if (existing.Bar.Registered && !existing.Window.IsVisible)
                {
                    existing.Window.Show();
                    existing.Bar.Reposition();
                }
                else if (!existing.Bar.Registered && existing.Window.IsVisible) existing.Window.Hide();
                continue;
            }
            var window = new DockWindow(_settings, _backend);
            window.SettingsMenuRequested += _options;
            window.SearchRequested += _search;
            window.StartRequested += _start;
            window.OdaRequested += _oda;
            window.SetOdaState(_odaState);
            var bar = new DockBar(window, id);
            _others.Add(id, (window, bar));
            // Position the HWND before its first visible frame, including on
            // displays with negative coordinates and different scale factors.
            bar.Apply(true, false);
            if (!bar.Registered) continue;
            window.Show();
            bar.Reposition();
        }
    }

    void Remove(nint id)
    {
        if (!_others.Remove(id, out var pair)) return;
        pair.Bar.Dispose();
        if (PresentationSource.FromVisual(pair.Window) != null) pair.Window.Close();
    }

    void Clear()
    {
        _timer.Stop();
        foreach (var id in _others.Keys.ToArray()) Remove(id);
    }

    public void Dispose() => Clear();

    delegate bool MonitorCallback(nint monitor, nint hdc, nint bounds, nint data);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(nint hdc, nint clip, MonitorCallback callback, nint data);
}
