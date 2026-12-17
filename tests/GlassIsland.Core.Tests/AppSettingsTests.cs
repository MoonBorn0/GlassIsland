using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class AppSettingsTests
{
    static string TempPath() => Path.Combine(Path.GetTempPath(), "gi-test-" + Guid.NewGuid(), "settings.json");

    [Fact]
    public void Defaults_MatchSpec()
    {
        var s = new AppSettings();
        Assert.True(s.Acrylic);
        Assert.False(s.LightGlass);
        Assert.False(s.HideNativeOsd);
        Assert.False(s.StartWithWindows);
    }

    [Fact]
    public void SaveThenLoad_RoundTrips()
    {
        var path = TempPath();
        new AppSettings { Acrylic = false, LightGlass = true, HideNativeOsd = true, StartWithWindows = true }.Save(path);
        Assert.Equal(new AppSettings { Acrylic = false, LightGlass = true, HideNativeOsd = true, StartWithWindows = true }, AppSettings.Load(path));
    }

    [Fact]
    public void Load_MissingOrCorruptFile_GivesDefaults()
    {
        var path = TempPath();
        Assert.Equal(new AppSettings(), AppSettings.Load(path));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{oops");
        Assert.Equal(new AppSettings(), AppSettings.Load(path));
    }
}
