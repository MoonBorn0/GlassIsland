using Xunit;

namespace GlassIsland.Core.Tests;

public class JumpListIdTests
{
    [Theory]
    [InlineData("Microsoft.Windows.Explorer", "f01b4d95cf55d32a")]
    [InlineData("Chrome", "5d696d521de238c3")]
    [InlineData("chrome", "5d696d521de238c3")]
    public void MatchesWindowsFileNames(string appId, string expected) =>
        Assert.Equal(expected, JumpListId.FileName(appId));
}
