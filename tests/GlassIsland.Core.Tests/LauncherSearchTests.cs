using Xunit;

namespace GlassIsland.Core.Tests;

public class LauncherSearchTests
{
    static LauncherItem App(string name) => new(name, name, LauncherItemKind.App);

    [Theory]
    [InlineData("IİıiŞĞÜÖÇ", "iiiiSguoc")]
    [InlineData("ISGUOC", "ışğüöç")]
    [InlineData("İstanbul", "  ıSTANBUL  ")]
    [InlineData("Çalıştır", "calistir")]
    [InlineData("Gu\u0308nlu\u0308k", "Günlük")]
    public void TurkishFormsMatchAsExactNames(string name, string query)
    {
        var item = App(name);
        Assert.Equal(item, LauncherSearch.Rank([App(query.Trim() + "a"), item], query).First());
    }

    [Fact]
    public void MatchQualityOutranksFrequency()
    {
        string[] expected = ["VSC", "VSCode", "My-VSC", "Visual Studio Code", "avsc", "av_sbc"];
        var input = expected.Reverse().Append("cvs").Select(App);
        var counts = expected.Select((id, n) => (id, n)).ToDictionary(x => x.id, x => x.n);
        Assert.Equal(expected, LauncherSearch.Rank(input, "vsc", counts).Select(i => i.Name));
    }

    [Fact]
    public void TiesUseCountThenKindThenLengthThenInputOrder()
    {
        LauncherItem[] items =
        [
            new("window", "go", LauncherItemKind.Window),
            App("good"), App("got"), App("gob"),
            new("popular", "gone", LauncherItemKind.Window)
        ];
        var counts = new Dictionary<string, int> { ["popular"] = 1 };
        Assert.Equal(["popular", "got", "gob", "good", "window"],
            LauncherSearch.Rank(items, "g", counts).Select(i => i.Id).ToArray());
        Assert.Equal(2, LauncherSearch.Rank(items, "g", max: 2).Count);
    }

    [Fact]
    public void BlankQueriesAndNonpositiveLimitsReturnNothing()
    {
        LauncherItem[] items = [App("Word")];
        Assert.Empty(LauncherSearch.Rank(items, "  "));
        Assert.Empty(LauncherSearch.Rank(items, ""));
        Assert.Empty(LauncherSearch.Rank(items, "wo", max: 0));
        Assert.Empty(LauncherSearch.Rank(items, "wo", max: -1));
    }
}
