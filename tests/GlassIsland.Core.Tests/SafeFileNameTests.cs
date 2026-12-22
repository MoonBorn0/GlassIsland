using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public sealed class SafeFileNameTests
{
    [Theory]
    [InlineData(@"..\..\x.exe", "x.exe")]
    [InlineData("/etc/passwd", "passwd")]
    [InlineData("C:evil.txt", "Cevil.txt")]
    [InlineData("  a\0<>\u202e\u200b\U000e0001\"|?*b. .", "ab")]
    [InlineData("", "dosya")]
    [InlineData(" ... ", "dosya")]
    [InlineData("con.txt", "_con.txt")]
    [InlineData("PRN .txt", "_PRN .txt")]
    [InlineData("AUX", "_AUX")]
    [InlineData("NUL.tar.gz", "_NUL.tar.gz")]
    [InlineData("com0", "_com0")]
    [InlineData("LPT9.txt", "_LPT9.txt")]
    [InlineData("COM¹.zip", "_COM¹.zip")]
    [InlineData("lpt²", "_lpt²")]
    [InlineData("COM³", "_COM³")]
    [InlineData("CONIN$", "_CONIN$")]
    [InlineData("conout$.log", "_conout$.log")]
    [InlineData("Desktop.INI", "_Desktop.INI")]
    [InlineData("COM10.txt", "COM10.txt")]
    public void Cleans(string input, string expected) => Assert.Equal(expected, SafeFileName.Clean(input));

    [Fact]
    public void KeepsExtensionAndWholeCharacters()
    {
        string stem = new('a', 115);
        Assert.Equal(stem + ".png", SafeFileName.Clean(stem + "📷xyz.png"));
        string name = SafeFileName.Clean(new string('b', 130) + "." + new string('c', 18) + "📷xyz");
        Assert.True(name.Length <= 120);
        Assert.DoesNotContain("�", name.EnumerateRunes().Select(r => r.ToString()));
    }
}
