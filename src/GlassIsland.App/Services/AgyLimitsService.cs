using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using GlassIsland.Core;

namespace GlassIsland.App.Services;

/// <summary>
/// Antigravity (Gemini) kotasını 5 dakikada bir `agy usage --output-format json` ile okur (komut ~3-4 sn sürer, arka planda).
/// agy kurulu değilse ya da komut başarısızsa sessizce geçer.
/// </summary>
internal sealed class AgyLimitsService(IslandWindow window) : IDisposable
{
    Timer? _timer;
    int _busy;
    DateTime? _lastRead;

    public void Start() => _timer = new Timer(_ => _ = PollAsync(), null, TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(5));

    static DateTime? LastUse()
    {
        try
        {
            var brain = new DirectoryInfo(CliWatcher.Brain);
            if (!brain.Exists) return null;
            DateTime? newest = null;
            foreach (var dir in brain.EnumerateDirectories())
            {
                var f = new FileInfo(Path.Combine(dir.FullName, ".system_generated", "logs", "transcript.jsonl"));
                if (f.Exists && (newest == null || f.LastWriteTimeUtc > newest)) newest = f.LastWriteTimeUtc;
            }
            return newest;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    static string? AgyPath()
    {
        var local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "agy", "bin", "agy.exe");
        if (File.Exists(local)) return local;
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            try
            {
                var p = Path.Combine(dir.Trim(), "agy.exe");
                if (File.Exists(p)) return p;
            }
            catch (ArgumentException) { }
        }
        return null;
    }

    async Task PollAsync()
    {
        if (Interlocked.Exchange(ref _busy, 1) != 0) return;
        try
        {
            if (AgyPath() is not { } agy) return;
            var lastUse = _lastRead == null ? null : LastUse();
            var started = DateTime.UtcNow;
            // `agy usage` tüm MCP sunucularını ayağa kaldırdığı için yalnızca gerektiğinde çalıştır.
            if (!AgyUsage.ShouldRead(_lastRead, lastUse, started)) return;
            var psi = new ProcessStartInfo(agy, "usage --output-format json")
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
            };
            using var p = Process.Start(psi);
            if (p == null) return;
            var read = p.StandardOutput.ReadToEndAsync();
            _ = p.StandardError.ReadToEndAsync();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            try { await p.WaitForExitAsync(cts.Token); }
            catch (OperationCanceledException) { try { p.Kill(true); } catch (InvalidOperationException) { } return; }
            var limits = AgyUsage.Parse(await read, DateTime.UtcNow);
            if (limits == null) return;
            _lastRead = started;
            if (window.Dispatcher.HasShutdownStarted) return;
            _ = window.Dispatcher.BeginInvoke(() => { window.Machine.SetLimits(limits); window.Refresh(); });
        }
        catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception or InvalidOperationException) { }
        finally { Interlocked.Exchange(ref _busy, 0); }
    }

    public void Dispose() => _timer?.Dispose();
}
