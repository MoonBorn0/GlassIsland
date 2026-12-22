using GlassIsland.Core;
using Xunit;

namespace GlassIsland.Core.Tests;

public class CalendarSourceTests
{
    [Theory]
    [InlineData("https")]
    [InlineData("webcal")]
    public void OnlyShowsHost(string scheme)
    {
        Assert.True(CalendarSource.TryParse($"{scheme}://example.org/private.ics?key=secret", out var source));
        Assert.True(source!.IsUrl);
        Assert.Equal("https://example.org/private.ics?key=secret", source.Location);
        Assert.Equal("example.org", source.Label);
        Assert.Equal(source.Label, source.ToString());
    }

    [Fact]
    public void AcceptsQuotedLocalPathWithoutReadingIt()
    {
        string path = Path.Combine(Path.GetTempPath(), "İş günleri.ICS");
        Assert.True(CalendarSource.TryParse($"\"{path}\"", out var source));
        Assert.False(source!.IsUrl);
        Assert.Equal(path, source.Location);
        Assert.Equal("İş günleri.ICS", source.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("http://example.org/private.ics")]
    [InlineData("ftp://example.org/private.ics")]
    [InlineData("file:///C:/calendar.ics")]
    [InlineData("https://")]
    [InlineData("calendar.ics")]
    [InlineData(@"\\server\share\a.ics")]
    [InlineData("//server/share/a.ics")]
    [InlineData(@"C:\a.txt")]
    [InlineData(@"C:relative.ics")]
    public void RefusesInvalidSources(string text)
    {
        Assert.False(CalendarSource.TryParse(text, out var source));
        Assert.Null(source);
    }
}
