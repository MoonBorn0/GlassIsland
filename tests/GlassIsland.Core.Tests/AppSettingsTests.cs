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
        Assert.False(s.ReplaceTaskbar);
    }

    [Fact]
    public void TaskbarReplacement_IsOptInForExistingDockUsers()
    {
        var path = TempPath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, """{"Dock":true}""");
        var settings = AppSettings.Load(path);
        Assert.True(settings.Dock);
        Assert.False(settings.ReplaceTaskbar);
        settings.ReplaceTaskbar = true;
        settings.Save(path);
        Assert.Equal(settings, AppSettings.Load(path));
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

    [Fact]
    public void GlassColor_SurvivesSaveAndLoad()
    {
        Assert.Equal("", new AppSettings().GlassColor);
        var path = TempPath();
        var saved = new AppSettings { GlassColor = "sapphire" };
        saved.Save(path);
        Assert.Equal("sapphire", AppSettings.Load(path).GlassColor);
    }
}
