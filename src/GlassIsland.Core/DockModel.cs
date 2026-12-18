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

    /// <summary>
    /// Kısayolu olmayan bir sabiti açmak için hedef. Kimlik uygulama listesindeyse (AppsFolder) onu kullanır.
    /// Bazı uygulamalar penceresini yardımcı bir süreçten açar ve listede olmayan bir kimlik verir (Steam:
    /// "Valve.Steam.Client", steamwebhelper.exe). O zaman yardımcının üst klasörlerindeki en yakın listedeki uygulamayı
    /// açar. Hiçbiri yoksa null (çağıran exe'yi çalıştırır). Liste okunamadıysa (boş) eski davranış: kimliği dener.
    /// </summary>
    public static string? LaunchTarget(DockApp app, IReadOnlyList<(string Id, string? Exe)> catalog, string windowsFolder)
    {
        const string apps = @"shell:AppsFolder\";
        if (app.AppId != null && (catalog.Count == 0 || catalog.Any(c => Match.Equals(c.Id, app.AppId))))
            return apps + app.AppId;
        if (app.Exe == null || Path.GetDirectoryName(app.Exe) is not { } dir) return null;
        if (catalog.FirstOrDefault(c => Match.Equals(c.Exe, app.Exe)).Id is { } same) return apps + same;

        static bool Within(string child, string parent) =>
            Match.Equals(child, parent) || child.StartsWith(parent.TrimEnd('\\') + @"\", StringComparison.OrdinalIgnoreCase);
        var best = catalog
            .Select(c => (c.Id, Dir: c.Exe != null && c.Exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                ? Path.GetDirectoryName(c.Exe) : null))
            // Sürücü kökü, "Program Files" gibi ortak klasörler ve Windows klasörü ilgisiz uygulamaları eşleştirmesin.
            .Where(c => c.Dir != null && c.Dir.TrimEnd('\\').Count(ch => ch == '\\') >= 2
                && !Within(c.Dir, windowsFolder) && Within(dir, c.Dir))
            .OrderByDescending(c => c.Dir!.Length)
            .FirstOrDefault();
        return best.Id == null ? null : apps + best.Id;
    }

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
        // Store sabiti (AUMID "Ad_yayıncı!Uygulama", exe'si yok) ↔ paket klasöründen çalışan pencere
        // (...\WindowsApps\Ad_sürüm_mimari__yayıncı\...exe). Pencerenin kendi AppID'si farklı olabilir.
        for (int i = 0; i < groups.Count; i++)
        {
            var pin = groups[i].App;
            if (groups[i].Windows.Count > 0 || PackageFolder(pin.AppId) is not var (name, hash)) continue;
            var candidates = running.Where(g => g.App.Exe is { } exe
                && exe.Contains($"\\{name}_", StringComparison.OrdinalIgnoreCase)
                && exe.Contains($"__{hash}\\", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (candidates.Length == 0) continue;
            groups[i] = groups[i] with { Windows = candidates.SelectMany(c => c.Windows).ToArray() };
            foreach (var c in candidates) running.Remove(c);
        }
        var order = new Dictionary<string, int>(Match);
        for (int i = 0; i < previous.Count; i++) order.TryAdd(previous[i], i);
        groups.AddRange(running.OrderBy(g => order.GetValueOrDefault(g.App.Id, int.MaxValue)));
        return groups.ToArray();
    }

    /// <summary>"Claude_pzs8sxrjxfjjc!Claude" → ("Claude", "pzs8sxrjxfjjc"); Store kimliği değilse null.</summary>
    public static (string Name, string Hash)? PackageFolder(string? appId)
    {
        if (appId is null) return null;
        int bang = appId.IndexOf('!');
        if (bang <= 0) return null;
        var family = appId[..bang];
        int us = family.LastIndexOf('_');
        if (us <= 0 || us == family.Length - 1) return null;
        return (family[..us], family[(us + 1)..]);
    }

    public static (DockAction Action, int Index) Decide(bool running, bool active, int windowCount, int lastClickedIndex)
    {
        if (!running || windowCount <= 0) return (DockAction.Launch, -1);
        if (!active) return (DockAction.Activate, 0);
        if (windowCount == 1) return (DockAction.Minimize, 0);
        return (DockAction.CycleNext, (Math.Max(0, lastClickedIndex) + 1) % windowCount);
    }
}
