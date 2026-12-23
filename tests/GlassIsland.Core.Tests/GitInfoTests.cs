using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public sealed class GitInfoTests
{
    [Fact]
    public void StatusReadsBranchCountsAndChangedEntries()
    {
        var value = GitInfo.ParseStatus("# branch.oid abcdef0123456789\n# branch.head main\n# branch.ab +2 -1\n1 .M N... 100644 100644 100644 a b file\n2 R. N... 100644 100644 100644 a b R100 new\0old\n? extra\nu x\n");
        Assert.Equal("main", value.Branch); Assert.Equal(2, value.Ahead); Assert.Equal(1, value.Behind); Assert.Equal(4, value.Changed);
    }

    [Fact]
    public void DetachedStatusUsesShortCommit()
    {
        var value = GitInfo.ParseStatus("# branch.oid 1234567890abcdef\n# branch.head (detached)\n");
        Assert.Equal("1234567", value.Branch);
    }

    [Fact]
    public void CommitTitleMayContainTabs()
    {
        var item = Assert.Single(GitInfo.ParseCommits("ab12\t1700000000\ta title\twith tab\n"));
        Assert.Equal("a title\twith tab", item.Title); Assert.Equal(DateTimeKind.Utc, item.TimeUtc.Kind);
    }

    [Fact]
    public void WorktreesSkipMainAndPrunable()
    {
        var list = GitInfo.ParseWorktrees("worktree C:/main\nHEAD abc\nbranch refs/heads/main\n\nworktree C:/linked\nHEAD def\nbranch refs/heads/feature\n\nworktree C:/gone\nprunable gitdir file points nowhere\n");
        var item = Assert.Single(list); Assert.Equal("C:/linked", item.Path); Assert.Equal("feature", item.Branch);
    }
}

[Collection("Dil")]
public sealed class RelativeTimeTests : IDisposable
{
    static readonly DateTime Now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);
    public void Dispose() => Lang.Use("");

    [Theory]
    [InlineData(0, "az önce", "just now")]
    [InlineData(5, "5 dk önce", "5 min ago")]
    [InlineData(130, "2 sa önce", "2 h ago")]
    [InlineData(3000, "2 gün önce", "2 d ago")]
    public void FollowsLanguage(int minutes, string turkish, string english)
    {
        Assert.Equal(turkish, GitInfo.RelativeTime(Now.AddMinutes(-minutes), Now));
        Lang.Use("en");
        Assert.Equal(english, GitInfo.RelativeTime(Now.AddMinutes(-minutes), Now));
    }
}
