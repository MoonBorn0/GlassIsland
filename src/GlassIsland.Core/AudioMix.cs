namespace GlassIsland.Core;

public sealed record AudioSession(string App, string SessionId, double Volume, bool Muted, bool Active);

public sealed record AppVolume(string App, IReadOnlyList<string> SessionIds, double Volume, bool Muted, bool Active);

public static class AudioMix
{
    public static IReadOnlyList<AppVolume> Group(IEnumerable<AudioSession> sessions) =>
        sessions.GroupBy(s => s.App, StringComparer.OrdinalIgnoreCase)
            .Select(g => new AppVolume(g.Key, g.Select(s => s.SessionId).ToArray(),
                g.Max(s => s.Volume), g.All(s => s.Muted), g.Any(s => s.Active)))
            .OrderByDescending(app => app.Active)
            .ThenBy(app => app.App, StringComparer.OrdinalIgnoreCase)
            .ToArray();
}
