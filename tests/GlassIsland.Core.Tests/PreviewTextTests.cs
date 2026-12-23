using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class PreviewTextTests
{
    [Fact]
    public void Decode_Utf8AndBomEncodings()
    {
        Assert.Equal("café", PreviewText.Decode(System.Text.Encoding.UTF8.GetBytes("café"), false));
        Assert.Equal("ok", PreviewText.Decode(new byte[] { 0xFF, 0xFE, 0x6F, 0, 0x6B, 0 }, false));
        Assert.Equal("ok", PreviewText.Decode(new byte[] { 0xFE, 0xFF, 0, 0x6F, 0, 0x6B }, false));
    }

    [Fact]
    public void Decode_DropsCutUtf8SequenceAndMarksTruncation()
    {
        Assert.Equal("a\n…", PreviewText.Decode(new byte[] { 0x61, 0xE2, 0x82 }, true));
    }

    [Fact]
    public void Decode_UsesLatin1AndRejectsBinary()
    {
        Assert.Equal("é", PreviewText.Decode(new byte[] { 0xE9 }, false));
        Assert.Null(PreviewText.Decode(new byte[] { 65, 0, 66 }, false));
    }

    [Fact]
    public void Size_UsesCurrentCulture()
    {
        Assert.Equal("12 KB", PreviewText.Size(12 * 1024));
        Assert.Equal("3,4 MB", PreviewText.Size((long)(3.4 * 1024 * 1024)));
    }
}
