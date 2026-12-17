using System.Globalization;
using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class TokenFormatterTests
{
    [Theory]
    [InlineData(0, "0")]
    [InlineData(950, "950")]
    [InlineData(1234, "1.2K")]
    [InlineData(45200, "45.2K")]
    [InlineData(1000000, "1M")]
    [InlineData(1350000, "1.4M")]
    public void Format_UsesCompactUnits(long tokens, string expected)
    {
        Assert.Equal(expected, TokenFormatter.Format(tokens));
    }

    [Fact]
    public void Format_IgnoresCurrentCulture()
    {
        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            Assert.Equal("1.2K", TokenFormatter.Format(1234));
        }
        finally { CultureInfo.CurrentCulture = old; }
    }
}
