using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class IslandLookTests
{
    [Fact]
    public void DefaultsKeepTheOriginalLookAndUnknownNamesFallBack()
    {
        Assert.Equal((143, 184, 255), IslandLook.Accent("").Soft);
        Assert.Equal((10, 108, 255), IslandLook.Accent("").Strong);
        Assert.Equal((1.0, 24.0), (IslandLook.Scale(""), IslandLook.Radius("")));
        Assert.Equal(IslandLook.Accent(""), IslandLook.Accent("yok"));
        Assert.Equal((1.0, 24.0), (IslandLook.Scale("yok"), IslandLook.Radius("yok")));
        Assert.All(new[] { "", "small", "large" }, s => Assert.InRange(IslandLook.Scale(s), 0.8, 1.3));
    }

    [Fact]
    public void WhiteTextIsReadableOnEveryStrongAccent()
    {
        static double Lin(int c) => c / 255.0 <= 0.03928 ? c / 255.0 / 12.92 : Math.Pow((c / 255.0 + 0.055) / 1.055, 2.4);
        foreach (var accent in IslandLook.Accents)
        {
            var (r, g, b) = accent.Strong;
            double contrast = 1.05 / (0.2126 * Lin(r) + 0.7152 * Lin(g) + 0.0722 * Lin(b) + 0.05);
            Assert.True(contrast >= 4.4, $"{accent.Key}: {contrast:0.0}");
        }
    }

    [Fact]
    public void GlassDefaultsAndKeysAreValid()
    {
        var smoke = IslandLook.Glass("");
        Assert.Equal("", smoke.Key);
        Assert.Equal("Füme", smoke.Name);
        Assert.Empty(smoke.Stops);
        Assert.False(smoke.Clear);
        Assert.Equal((255, 255, 255), smoke.Rim);
        Assert.Equal(smoke, IslandLook.Glass("yok"));
        Assert.Equal(smoke, IslandLook.Glass(null));
        Assert.Equal(9, IslandLook.Glasses.Count);
        Assert.Equal(IslandLook.Glasses.Count, IslandLook.Glasses.Select(g => g.Key).Distinct().Count());
        Assert.All(IslandLook.Glasses.Skip(1).Where(g => !g.Clear), g => Assert.True(g.Stops.Length >= 2, g.Key));

        var clear = IslandLook.Glasses[^1];
        Assert.Equal("clear", clear.Key);
        Assert.Equal("Şeffaf", clear.Name);
        Assert.True(clear.Clear);
        Assert.Empty(clear.Stops);
        Assert.Equal((255, 255, 255), clear.Rim);
        Assert.Equal(clear, IslandLook.Glass("clear"));
    }

    [Fact]
    public void WhiteTextIsReadableOnEveryGlassTint()
    {
        static double Blend(int c) => (c * 0xE0 + 255 * (255 - 0xE0)) / (255.0 * 255.0);
        static double Lin(double s) => s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        foreach (var tint in IslandLook.Glasses.Where(g => !g.Clear))
        {
            foreach (var (r, g, b) in tint.Stops)
            {
                double l = 0.2126 * Lin(Blend(r)) + 0.7152 * Lin(Blend(g)) + 0.0722 * Lin(Blend(b));
                double contrast = 1.05 / (l + 0.05);
                Assert.True(contrast >= 4.5, $"{tint.Key} ({r},{g},{b}): {contrast:0.00}");
            }
        }
    }

    [Fact]
    public void PetAndDownloadWidenTheIdleIsland()
    {
        var idle = new IslandView(IslandViewKind.Idle);
        double width = IslandLayout.SizeFor(idle, false, false).Width;
        Assert.True(IslandLayout.SizeFor(idle, false, false, pet: true).Width > width);
        Assert.True(IslandLayout.SizeFor(idle with { Download = new("a", 1, 0, false) }, false, false).Width > width);
        Assert.Equal(56, IslandLayout.SizeFor(idle, false, true, pet: true).Width);
    }
}

public class IslandLookNameTests
{
    [Fact]
    public void EveryChoiceHasAnEnglishName() => Assert.All(
        IslandLook.Accents.Select(a => a.Name)
            .Concat(IslandLook.Glasses.Select(g => g.Name))
            .Concat(IslandLook.Sizes.Select(s => s.Name))
            .Concat(IslandLook.Corners.Select(c => c.Name)),
        name => Assert.Contains(name, Lang.EnglishTexts.Keys));
}
