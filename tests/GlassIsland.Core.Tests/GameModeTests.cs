using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class GameModeTests
{
    static readonly HashSet<string> Known = new(StringComparer.OrdinalIgnoreCase) { @"C:\Oyun\oyun.exe" };

    [Theory]
    [InlineData(@"c:\oyun\OYUN.exe", false, true)]
    [InlineData(@"D:\SteamLibrary\steamapps\common\Balatro\Balatro.exe", false, true)]
    [InlineData(@"C:\Program Files\Google\Chrome\Application\chrome.exe", false, false)]
    [InlineData(null, false, false)]
    [InlineData(null, true, true)]
    public void Detects(string? exe, bool exclusive, bool expected) => Assert.Equal(expected, GameDetector.IsGame(exe, Known, exclusive));

    [Fact]
    public void AltTabDoesNotEndTheSessionButClosingDoes()
    {
        var t = new DateTime(2026, 12, 22);
        var s = new GameSession();
        Assert.Equal(GameChange.None, s.Update(false, false, t));
        Assert.Equal(GameChange.Started, s.Update(true, true, t));
        Assert.Equal(GameChange.None, s.Update(true, true, t.AddMinutes(30)));
        Assert.Equal(GameChange.None, s.Update(false, true, t.AddMinutes(30).AddSeconds(59)));
        Assert.Equal(GameChange.Ended, s.Update(false, true, t.AddMinutes(31)));
        Assert.Equal(GameChange.Started, s.Update(true, true, t.AddMinutes(32)));
        Assert.Equal(GameChange.Ended, s.Update(false, false, t.AddMinutes(32).AddSeconds(2)));
        Assert.Equal(GameChange.None, s.Update(false, false, t.AddMinutes(33)));
    }
}
