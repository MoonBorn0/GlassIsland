namespace GlassIsland.Core;

public record DockApp(string Name, string? AppId, string? Exe, string? Shortcut = null)
{
    public string Id => AppId ?? Exe?.ToLowerInvariant() ?? Shortcut!;
}

public record DockGroup(DockApp App, IReadOnlyList<nint> Windows);
public enum DockAction { Launch, Minimize, Activate, CycleNext }

public static class DockModel
{
    static readonly StringComparer Match = StringComparer.OrdinalIgnoreCase;

    // Preserve the previous order across Z-order changes. Within each group the
    // input remains in EnumWindows order (most recently used first).
    public static DockGroup[] Group(IEnumerable<DockApp> pins, IEnumerable<(DockApp App, nint Handle)> windows,
        IReadOnlyList<string> previous)
    {
        var groups = pins.DistinctBy(p => p.Id, Match).Select(p => new DockGroup(p, [])).ToList();
        var running = windows.GroupBy(w => w.App.Id, Match)
            .Select(batch => new DockGroup(batch.First().App, batch.Select(w => w.Handle).ToArray())).ToList();
        // Reserve exact matches before considering an exe fallback. Never
        // collapse two explicit AppIDs just because they share a host.
        for (int i = 0; i < groups.Count; i++)
        {
            var exact = running.Find(g => Match.Equals(g.App.Id, groups[i].App.Id));
            if (exact == null) continue;
            groups[i] = groups[i] with { Windows = exact.Windows };
            running.Remove(exact);
        }
        for (int i = 0; i < groups.Count; i++)
        {
            var pin = groups[i].App;
            if (groups[i].Windows.Count > 0 || pin.Exe == null) continue;
            var candidates = running.Where(g => Match.Equals(pin.Exe, g.App.Exe)
                && (pin.AppId == null || g.App.AppId == null)).ToArray();
            if (candidates.Length != 1) continue;
            groups[i] = groups[i] with { Windows = candidates[0].Windows };
            running.Remove(candidates[0]);
        }
        var order = new Dictionary<string, int>(Match);
        for (int i = 0; i < previous.Count; i++) order.TryAdd(previous[i], i);
        groups.AddRange(running.OrderBy(g => order.GetValueOrDefault(g.App.Id, int.MaxValue)));
        return groups.ToArray();
    }

    public static (DockAction Action, int Index) Decide(bool running, bool active, int windowCount, int lastClickedIndex)
    {
        if (!running || windowCount <= 0) return (DockAction.Launch, -1);
        if (!active) return (DockAction.Activate, 0);
        if (windowCount == 1) return (DockAction.Minimize, 0);
        return (DockAction.CycleNext, (Math.Max(0, lastClickedIndex) + 1) % windowCount);
    }
}
