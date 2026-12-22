using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class AudioMixTests
{
    [Fact]
    public void GroupsIgnoringCaseAndKeepsAllSessionIds()
    {
        var app = Assert.Single(AudioMix.Group(new[]
        {
            new AudioSession("Player", "a", 0.2, true, false),
            new AudioSession("PLAYER", "b", 0.8, false, true),
            new AudioSession("player", "c", 0.4, true, false),
        }));

        Assert.Equal("Player", app.App);
        Assert.Equal(new[] { "a", "b", "c" }, app.SessionIds);
        Assert.Equal(0.8, app.Volume);
        Assert.False(app.Muted);
        Assert.True(app.Active);
    }

    [Fact]
    public void OrdersActiveAppsFirstThenByNameIgnoringCase()
    {
        var apps = AudioMix.Group(new[]
        {
            new AudioSession("Z", "1", 0.3, true, false),
            new AudioSession("Y", "2", 0.4, false, true),
            new AudioSession("a", "3", 0.5, false, false),
            new AudioSession("b", "4", 0.6, true, true),
            new AudioSession("Z", "5", 0.7, true, false),
        });

        Assert.Equal(new[] { "b", "Y", "a", "Z" }, apps.Select(app => app.App));
        Assert.True(apps[3].Muted);
        Assert.False(apps[3].Active);
    }

    [Fact]
    public void NoSessionsReturnsNoApps() => Assert.Empty(AudioMix.Group(Array.Empty<AudioSession>()));
}
