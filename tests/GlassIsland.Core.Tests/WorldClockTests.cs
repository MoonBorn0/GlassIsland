using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public sealed class WorldClockTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("saatler").FullName;
    string FileName => Path.Combine(_dir, "clocks.json");

    [Fact]
    public void AllCitiesResolve()
    {
        Assert.InRange(WorldClock.Cities.Count, 55, 70);
        foreach (var city in WorldClock.Cities)
        {
            Assert.Equal(city, WorldClock.Find(city.Name));
            Assert.NotNull(TimeZoneInfo.FindSystemTimeZoneById(city.ZoneId));
        }
    }

    [Theory]
    [InlineData("  ıSTANBUL ", "İstanbul")]
    [InlineData("ISTANBUL", "İstanbul")]
    [InlineData("SİKAGO", "Şikago")]
    [InlineData("Chicago", "Şikago")]
    [InlineData("baku", "Bakü")]
    [InlineData("lond", "Londra")]
    [InlineData("New", null)]
    [InlineData(" ", null)]
    [InlineData("Atlantis", null)]
    public void Matches(string text, string? name) => Assert.Equal(name, WorldClock.Find(text)?.Name);

    [Fact]
    public void ListKeepsOnlyKnownDistinctCities()
    {
        File.WriteAllText(FileName, """["Berlin","London","Londra","Atlantis","Par",null]""");
        var list = new ClockList(FileName);
        Assert.Equal(new[] { "Berlin", "Londra" }, list.Items.Select(c => c.Name));
        int changes = 0;
        list.Changed += () => changes++;
        Assert.False(list.Add("berlin"));
        foreach (var name in new[] { "Paris", "Tokyo", "Roma", "Pekin" }) Assert.True(list.Add(name));
        Assert.False(list.Add("Bakü"));
        list.Remove(WorldClock.Find("Roma")!);
        Assert.Equal(5, changes);
        Assert.Equal(list.Items, new ClockList(FileName).Items);
        Assert.False(File.Exists(FileName + ".tmp"));
    }

    [Fact]
    public void PreservesBrokenFile()
    {
        File.WriteAllText(FileName, "[");
        var list = new ClockList(FileName);
        Assert.Empty(list.Items);
        Assert.True(list.Add("Paris"));
        Assert.Equal("[", File.ReadAllText(FileName + ".bozuk"));
    }

    [Fact]
    public void MidnightAndFractionalOffsets()
    {
        var now = new DateTime(2026, 1, 1, 23, 45, 0, DateTimeKind.Utc);
        var delhi = WorldClock.Find("Delhi")!;
        Assert.Equal(("05:15", "+5 sa 30 dk", "yarın"), WorldClock.Describe(delhi, now, TimeZoneInfo.Utc));
        var local = TimeZoneInfo.FindSystemTimeZoneById(delhi.ZoneId);
        Assert.Equal(("05:15", "aynı saat", ""), WorldClock.Describe(delhi, now, local));
        Assert.Equal(("23:45", "-5 sa 30 dk", "dün"), WorldClock.Describe(WorldClock.Find("Londra")!, now, local));
    }

    [Fact]
    public void SpringForwardUsesOffsetAtThatInstant()
    {
        var city = WorldClock.Find("New York")!;
        var now = new DateTime(2026, 3, 8, 6, 59, 0, DateTimeKind.Utc);
        Assert.Equal(("01:59", "-5 sa", ""), WorldClock.Describe(city, now, TimeZoneInfo.Utc));
        Assert.Equal(("03:00", "-4 sa", ""), WorldClock.Describe(city, now.AddMinutes(1), TimeZoneInfo.Utc));
    }

    public void Dispose() => Directory.Delete(_dir, true);
}
