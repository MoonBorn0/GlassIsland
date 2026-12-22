using Xunit;

namespace GlassIsland.Core.Tests;

public class ShellLinkHeaderTests
{
    // Bayraklar gerçek dosyalardan: Windows PowerShell'in "Yönetici olarak çalıştır" ve sıradan görevi.
    [Theory]
    [InlineData(0xA020C3u, true)]
    [InlineData(0xA022C3u, true)]
    [InlineData(0xA002C3u, false)]
    public void ReadsRunAsAdministratorFlag(uint flags, bool expected)
    {
        var data = new byte[100];
        BitConverter.GetBytes(flags).CopyTo(data, 16 + 20); // Bağlantı dosyada 16. bayttan başlıyor.
        Assert.Equal(expected, ShellLinkHeader.RunsAsAdmin(data, 16));
    }

    [Fact]
    public void TruncatedHeaderIsNotAdministrator() =>
        Assert.False(ShellLinkHeader.RunsAsAdmin(new byte[30], 16));
}
