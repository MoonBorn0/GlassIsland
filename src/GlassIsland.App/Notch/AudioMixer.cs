using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using GlassIsland.Core;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace GlassIsland.App.Notch;

internal static class AudioMixer
{
    internal const string SystemSounds = "Sistem sesleri";
    static readonly ConcurrentDictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase);

    static bool AudioError(Exception e) =>
        e is COMException or InvalidOperationException or UnauthorizedAccessException or InvalidCastException;

    internal static (IReadOnlyList<AppVolume> Apps, IReadOnlyList<(string Id, string Name)> Outputs, string? DefaultId) Read()
    {
        var outputs = new List<(string Id, string Name)>();
        try
        {
            using var devices = new MMDeviceEnumerator();
            foreach (var device in devices.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                try
                {
                    using (device) outputs.Add((device.ID, device.FriendlyName));
                }
                catch (Exception e) when (AudioError(e)) { }
            }
        }
        catch (Exception e) when (AudioError(e)) { }

        var sessions = new List<AudioSession>();
        var defaultId = VisitSessions((session, active) =>
        {
            var name = session.IsSystemSoundsSession ? SystemSounds : ProcessName((int)session.GetProcessID);
            if (name == null) return;
            var audio = session.SimpleAudioVolume;
            sessions.Add(new(name, session.GetSessionInstanceIdentifier, audio.Volume, audio.Mute, active));
        });
        return (AudioMix.Group(sessions), outputs, defaultId);
    }

    static string? ProcessName(int id)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            var name = process.ProcessName;
            try
            {
                if (process.MainModule?.FileName is { } path)
                    return Names.GetOrAdd(path, file =>
                    {
                        var description = FileVersionInfo.GetVersionInfo(file).FileDescription;
                        return string.IsNullOrWhiteSpace(description) ? name : description.Trim();
                    });
            }
            catch (Exception e) when (e is Win32Exception or IOException or UnauthorizedAccessException) { }
            return name;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception) { return null; }
    }

    static string? VisitSessions(Action<AudioSessionControl, bool> visit)
    {
        string? id = null;
        try
        {
            using var devices = new MMDeviceEnumerator();
            using var device = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            id = device.ID;
            var sessions = device.AudioSessionManager.Sessions;
            for (int i = 0; i < sessions.Count; i++)
            {
                try
                {
                    using var session = sessions[i];
                    var state = session.State;
                    if (state != AudioSessionState.AudioSessionStateExpired)
                        visit(session, state == AudioSessionState.AudioSessionStateActive);
                }
                catch (Exception e) when (AudioError(e)) { }
            }
        }
        catch (Exception e) when (AudioError(e)) { }
        return id;
    }

    internal static void SetVolume(IReadOnlyList<string> sessionIds, double volume) =>
        VisitSessions((session, _) =>
        {
            if (!sessionIds.Contains(session.GetSessionInstanceIdentifier)) return;
            var audio = session.SimpleAudioVolume;
            audio.Volume = (float)Math.Clamp(volume, 0, 1);
            if (volume > 0 && audio.Mute) audio.Mute = false;
        });

    internal static void SetMuted(IReadOnlyList<string> sessionIds, bool muted) =>
        VisitSessions((session, _) =>
        {
            if (sessionIds.Contains(session.GetSessionInstanceIdentifier)) session.SimpleAudioVolume.Mute = muted;
        });

    internal static bool SetDefaultOutput(string id) => SetDefault(DataFlow.Render, id);
    internal static bool SetDefaultInput(string id) => SetDefault(DataFlow.Capture, id);

    static bool SetDefault(DataFlow flow, string id)
    {
        try
        {
            // İletişim cihazı bilerek ayrı seçilmiş olabilir (ör. SteelSeries Sonar'ın sohbet kanalı); öyleyse ona dokunma.
            using var devices = new MMDeviceEnumerator();
            bool together = DefaultId(devices, flow, Role.Communications) == DefaultId(devices, flow, Role.Multimedia);
            var policy = (IPolicyConfig)new PolicyConfig();
            try
            {
                bool success = policy.SetDefaultEndpoint(id, (int)Role.Console) >= 0;
                success &= policy.SetDefaultEndpoint(id, (int)Role.Multimedia) >= 0;
                if (together) success &= policy.SetDefaultEndpoint(id, (int)Role.Communications) >= 0;
                return success;
            }
            finally { Marshal.ReleaseComObject(policy); }
        }
        catch (Exception e) when (AudioError(e)) { return false; }
    }

    internal static (IReadOnlyList<(string Id, string Name)> Inputs, string? DefaultId) ReadInputs()
    {
        var inputs = new List<(string Id, string Name)>();
        string? defaultId = null;
        try
        {
            using var devices = new MMDeviceEnumerator();
            foreach (var device in devices.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
                try { using (device) inputs.Add((device.ID, device.FriendlyName)); }
                catch (Exception e) when (AudioError(e)) { }
            try { defaultId = DefaultId(devices, DataFlow.Capture, Role.Multimedia); }
            catch (Exception e) when (AudioError(e)) { }
        }
        catch (Exception e) when (AudioError(e)) { }
        return (inputs, defaultId);
    }

    static string DefaultId(MMDeviceEnumerator devices, DataFlow flow, Role role)
    {
        using var device = devices.GetDefaultAudioEndpoint(flow, role);
        return device.ID;
    }

    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    class PolicyConfig { }

    // Belgelenmemiş COM arabiriminde kullanılmayan yöntemler de tablodaki sırayı korur.
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat();
        [PreserveSig] int GetDeviceFormat();
        [PreserveSig] int ResetDeviceFormat();
        [PreserveSig] int SetDeviceFormat();
        [PreserveSig] int GetProcessingPeriod();
        [PreserveSig] int SetProcessingPeriod();
        [PreserveSig] int GetShareMode();
        [PreserveSig] int SetShareMode();
        [PreserveSig] int GetPropertyValue();
        [PreserveSig] int SetPropertyValue();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
        [PreserveSig] int SetEndpointVisibility();
    }
}
