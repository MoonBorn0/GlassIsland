using System.Net;
using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class PhoneDropSafetyTests
{
    [Theory]
    [InlineData("fatura.lnk", "fatura.lnk.download")]
    [InlineData("a.URL", "a.URL.download")]
    [InlineData("x.library-ms. ", "x.library-ms.download")]
    [InlineData("resim.jpg", "resim.jpg")]
    public void ShortcutsThatWindowsReadsByItselfAreDefused(string name, string safe) => Assert.Equal(safe, SafeFileName.Clean(name));

    [Fact]
    public void StartRemovesOnlyItsOwnLeftovers()
    {
        var folder = Directory.CreateTempSubdirectory("telefon").FullName;
        try
        {
            var own = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".glassisland-part");
            var others = new[] { "tez.glassisland-part", "a.part", "b.crdownload" }.Select(n => Path.Combine(folder, n)).ToArray();
            foreach (var file in others.Append(own)) File.WriteAllText(file, "x");
            using var drop = new PhoneDrop(folder, IPAddress.Loopback);
            drop.Start();
            Assert.False(File.Exists(own));
            Assert.All(others, f => Assert.True(File.Exists(f)));
        }
        finally { Directory.Delete(folder, true); }
    }
}
