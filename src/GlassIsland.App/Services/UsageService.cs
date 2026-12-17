using System;
using System.IO;
using System.Threading;

namespace GlassIsland.App.Services;

internal sealed class UsageService(IslandWindow window) : IDisposable
{
    readonly UsageScanner _scanner = new();
    Timer? _timer;
    int _busy;

    public void Start() => _timer = new Timer(_ => Poll(), null, 3000, 60000);

    void Poll()
    {
        if (Interlocked.Exchange(ref _busy, 1) != 0) return;
        try
        {
            var usage = _scanner.Scan(Path.Combine(ClaudeWatcher.ConfigDir, "projects"),
                CliWatcher.Sessions, CliWatcher.Brain, DateTime.UtcNow);
            if (usage.Count == 0 || window.Dispatcher.HasShutdownStarted) return;
            window.Dispatcher.BeginInvoke(() =>
            {
                foreach (var item in usage) window.Machine.SetUsage(item);
                window.Refresh();
            });
        }
        catch (ArgumentException) { /* geçersiz klasör yolu */ }
        finally { Interlocked.Exchange(ref _busy, 0); }
    }

    public void Dispose() => _timer?.Dispose();
}
