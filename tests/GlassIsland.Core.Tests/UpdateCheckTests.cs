using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class UpdateCheckTests
{
    static readonly DateTime Now = new(2026, 12, 22, 10, 0, 0, DateTimeKind.Utc);
    static readonly Version Current = new(0, 1, 0, 0);

    static string Release(string tag, string url = "https://github.com/MoonBorn0/GlassIsland/releases/tag/x", string extra = "") =>
        $$"""{"tag_name":"{{tag}}","html_url":"{{url}}"{{extra}}}""";

    [Theory]
    [InlineData("v0.2.0", "0.2.0")]
    [InlineData("0.1.1", "0.1.1")]
    [InlineData("v1.0", "1.0")]
    [InlineData("v0.1.0", null)]
    [InlineData("v0.1", null)]
    [InlineData("v0.0.9", null)]
    [InlineData("deneme", null)]
    public void FindsOnlyNewerVersions(string tag, string? expected) =>
        Assert.Equal(expected, UpdateCheck.Newer(Release(tag), Current)?.Version);

    [Theory]
    [InlineData("""{"message":"Not Found"}""")]
    [InlineData("[]")]
    [InlineData("<html>")]
    [InlineData("")]
    public void UnexpectedAnswerIsSilent(string json) => Assert.Null(UpdateCheck.Newer(json, Current));

    [Fact]
    public void SkipsPrereleasesAndForeignLinks()
    {
        Assert.Null(UpdateCheck.Newer(Release("v9.0.0", extra: ",\"prerelease\":true"), Current));
        Assert.Null(UpdateCheck.Newer(Release("v9.0.0", "https://example.com/MoonBorn0/GlassIsland/"), Current));
        Assert.Null(UpdateCheck.Newer(Release("v9.0.0", "file:///C:/x.exe"), Current));
    }

    [Fact]
    public void CardWaitsForDoNotDisturbAndCanBeDismissed()
    {
        var machine = new IslandStateMachine { DoNotDisturb = true };
        var update = new AppUpdate("0.2.0", "https://github.com/MoonBorn0/GlassIsland/releases/tag/v0.2.0");
        Assert.False(machine.ShowUpdate(update, Now));
        machine.DoNotDisturb = false;
        Assert.Equal(IslandViewKind.Idle, machine.Current(Now).Kind);
        Assert.True(machine.ShowUpdate(update, Now));
        Assert.Equal((IslandViewKind.Update, update), (machine.Current(Now).Kind, machine.Current(Now).Update));
        Assert.False(IslandLayout.IsPanelOpen(IslandViewKind.Update, true));
        Assert.Equal(IslandViewKind.Idle, machine.Current(Now + IslandStateMachine.UpdateDuration).Kind);
        machine.ShowUpdate(update, Now);
        machine.DismissUpdate();
        Assert.Equal(IslandViewKind.Idle, machine.Current(Now).Kind);
    }
}
