using System.Globalization;

namespace GlassIsland.Core;

public sealed record GitStatus(string Branch, int Ahead, int Behind, int Changed);
public sealed record GitCommit(string Hash, DateTime TimeUtc, string Title);
public sealed record GitWorktree(string Path, string Branch);

/// <summary>git çıktılarını okur.</summary>
public static class GitInfo
{
    public static GitStatus ParseStatus(string text)
    {
        string branch = "main", oid = ""; int ahead = 0, behind = 0, changed = 0;
        foreach (var line in text.Split('\n'))
        {
            var value = line.TrimEnd('\r');
            if (value.StartsWith("# branch.head ", StringComparison.Ordinal))
            { branch = value[14..]; if (branch == "(detached)") branch = "detached"; }
            else if (value.StartsWith("# branch.ab ", StringComparison.Ordinal))
            {
                foreach (var part in value[12..].Split(' '))
                    if (part.Length > 1 && int.TryParse(part[1..], out var n)) { if (part[0] == '+') ahead = n; else if (part[0] == '-') behind = n; }
            }
            else if (value.StartsWith("1 ", StringComparison.Ordinal) || value.StartsWith("2 ", StringComparison.Ordinal) || value.StartsWith("u ", StringComparison.Ordinal) || value.StartsWith("? ", StringComparison.Ordinal)) changed++;
            else if (value.StartsWith("# branch.oid ", StringComparison.Ordinal)) oid = value[13..];
        }
        if (branch == "detached" && oid.Length > 0) branch = oid.Length > 7 ? oid[..7] : oid;
        return new(branch, ahead, behind, changed);
    }

    public static IReadOnlyList<GitCommit> ParseCommits(string text)
    {
        var result = new List<GitCommit>();
        foreach (var line in text.Split('\n'))
        {
            var p = line.TrimEnd('\r').Split('\t', 3);
            if (p.Length >= 2 && long.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds))
                result.Add(new(p[0], DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime, p.Length == 3 ? p[2] : ""));
        }
        return result;
    }

    public static IReadOnlyList<GitWorktree> ParseWorktrees(string text)
    {
        var blocks = text.Contains('\0') ? text.Split('\0', StringSplitOptions.RemoveEmptyEntries) : text.Split('\n');
        var result = new List<GitWorktree>(); string? path = null, branch = ""; bool prunable = false; int index = 0;
        void Finish() { if (path != null) { if (index++ > 0 && !prunable) result.Add(new(path, branch)); path = null; branch = ""; prunable = false; } }
        foreach (var raw in blocks)
        {
            var s = raw.TrimEnd('\r');
            if (s.Length == 0) { Finish(); continue; }
            if (s.StartsWith("worktree ", StringComparison.Ordinal)) { Finish(); path = s[9..]; }
            else if (s.StartsWith("branch ", StringComparison.Ordinal)) branch = s[7..].Replace("refs/heads/", "", StringComparison.Ordinal);
            else if (s.StartsWith("detached", StringComparison.Ordinal)) branch = "detached";
            else if (s.StartsWith("prunable", StringComparison.Ordinal)) prunable = true;
        }
        Finish(); return result;
    }

    public static string RelativeTime(DateTime utc, DateTime nowUtc)
    {
        var minutes = Math.Max(0, (int)(nowUtc.ToUniversalTime() - DateTime.SpecifyKind(utc, DateTimeKind.Utc)).TotalMinutes);
        if (minutes < 1) return Lang.T("az önce");
        if (minutes < 60) return Lang.F("{0} dk önce", minutes);
        int hours = minutes / 60; if (hours < 24) return Lang.F("{0} sa önce", hours);
        int days = hours / 24; if (days < 30) return Lang.F("{0} gün önce", days);
        return DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime().ToString("d MMM yyyy", Lang.Culture);
    }
}
