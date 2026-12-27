namespace GlassIsland.Core;

public sealed record LimitForecast(LimitWindowKind Window, DateTime? RunsOutAtUtc);

/// <summary>Gözlenen kullanım örneklerinden limitin biteceği zamanı hesaplar.</summary>
public sealed class LimitForecaster
{
    sealed class SourceState
    {
        public SourceLimits? Limits;
        public readonly List<(DateTime At, double Used)> Samples = [];
    }

    readonly Dictionary<string, SourceState> _sources = new(StringComparer.OrdinalIgnoreCase);

    public void Add(SourceLimits limits)
    {
        if (!_sources.TryGetValue(limits.Source, out var state))
            _sources[limits.Source] = state = new SourceState();
        var previous = state.Limits?.FiveHour;
        var current = limits.FiveHour;
        if (previous != null && current != null &&
            (Math.Abs((current.ResetsAtUtc - previous.ResetsAtUtc).TotalMinutes) > 10 ||
             current.UsedPercent < previous.UsedPercent - 5))
            state.Samples.Clear();
        state.Limits = limits;
        if (current == null) return;
        if (state.Samples.Count > 0 && limits.UpdatedAt <= state.Samples[^1].At) return;
        state.Samples.Add((limits.UpdatedAt, current.UsedPercent));
        var cutoff = limits.UpdatedAt - TimeSpan.FromMinutes(45);
        state.Samples.RemoveAll(s => s.At < cutoff);
    }

    public LimitForecast? For(string source, DateTime now)
    {
        if (!_sources.TryGetValue(source, out var state) || state.Limits is not { } limits) return null;
        var five = Project(limits.FiveHour, LimitWindowKind.FiveHour, state.Samples, limits.UpdatedAt, now);
        if (five is { RunsOutAtUtc: not null }) return five;
        var week = Project(limits.Week, LimitWindowKind.Week, null, limits.UpdatedAt, now);
        if (week is { RunsOutAtUtc: not null }) return week;
        return five;
    }

    static LimitForecast? Project(LimitWindow? window, LimitWindowKind kind,
        List<(DateTime At, double Used)>? samples, DateTime updatedAt, DateTime now)
    {
        if (window == null || now >= window.ResetsAtUtc || window.UsedPercent >= 100) return null;
        double pace;
        if (kind == LimitWindowKind.FiveHour)
        {
            if (now - updatedAt > TimeSpan.FromMinutes(15)) return null;
            if (samples!.Count > 0) window = window with { UsedPercent = samples[^1].Used };
            var recent = samples.Where(s => s.At >= updatedAt - TimeSpan.FromMinutes(45)).ToArray();
            if (recent.Length >= 2 && recent[^1].At - recent[0].At >= TimeSpan.FromMinutes(10))
                pace = (recent[^1].Used - recent[0].Used) / (recent[^1].At - recent[0].At).TotalHours;
            else
            {
                var elapsed = updatedAt - (window.ResetsAtUtc - TimeSpan.FromHours(5));
                if (elapsed < TimeSpan.FromMinutes(20) || window.UsedPercent < 5) return null;
                pace = window.UsedPercent / elapsed.TotalHours;
            }
        }
        else
        {
            var elapsed = updatedAt - (window.ResetsAtUtc - TimeSpan.FromDays(7));
            if (elapsed < TimeSpan.FromHours(24) || window.UsedPercent < 5) return null;
            pace = window.UsedPercent / elapsed.TotalHours;
        }
        if (pace <= 0) return null;
        var projected = updatedAt.AddHours((100 - window.UsedPercent) / pace);
        if (projected >= window.ResetsAtUtc) return kind == LimitWindowKind.FiveHour ? new(kind, null) : null;
        return new(kind, projected < now ? now : projected);
    }

    public void Clear() => _sources.Clear();

    public static string Text(LimitForecast forecast, DateTime? runsOutLocal, DateTime nowLocal)
    {
        if (forecast.RunsOutAtUtc == null) return Lang.T("Bu hızla yeter");
        if (forecast.Window == LimitWindowKind.FiveHour)
            return Lang.F("Bu hızla ~{0} biter", runsOutLocal!.Value.ToString("HH:mm"));
        var day = runsOutLocal!.Value.Date;
        if (day == nowLocal.Date) return Lang.T("Hafta bu hızla bugün biter");
        if (day == nowLocal.Date.AddDays(1)) return Lang.T("Hafta bu hızla yarın biter");
        var dayName = runsOutLocal.Value.ToString("dddd", Lang.English
            ? System.Globalization.CultureInfo.GetCultureInfo("en-US")
            : System.Globalization.CultureInfo.GetCultureInfo("tr-TR"));
        if (!Lang.English) dayName = dayName.ToLower(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"));
        return Lang.F("Hafta bu hızla {0} biter", dayName);
    }
}
