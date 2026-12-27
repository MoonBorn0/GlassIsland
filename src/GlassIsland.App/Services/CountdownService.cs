using System;
using System.Windows.Threading;
using GlassIsland.Core;

namespace GlassIsland.App.Services;

internal sealed class CountdownService : IDisposable
{
    readonly IslandWindow _window;
    readonly SideStore _store;
    readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(20) };
    Countdown? _last;

    public CountdownService(IslandWindow window, SideStore store)
    {
        _window = window;
        _store = store;
        _timer.Tick += (_, _) => Update();
        _store.Changed += Update;
        Update();
        _timer.Start();
    }

    void Update()
    {
        var next = LessonPlan.CountdownFor(_store.Data.Lessons, _store.Data.Exams, DateTime.Now);
        if (next == _last) return;
        _last = next;
        _window.Machine.SetCountdown(next);
        _window.Refresh();
    }

    public void Start() => _timer.Start();

    public void Dispose()
    {
        _timer.Stop();
        _store.Changed -= Update;
        _last = null;
        _window.Machine.SetCountdown(null);
        _window.Refresh();
    }
}
