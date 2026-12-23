using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

/// <summary>Dil herkese ortak; değiştiren testler diğerleriyle aynı anda çalışmaz.</summary>
[CollectionDefinition("Dil", DisableParallelization = true)]
public class LanguageCollection;

[Collection("Dil")]
public sealed class LangTests : IDisposable
{
    public void Dispose() => Lang.Use("");

    [Fact]
    public void TurkishByDefaultAndSwitchable()
    {
        Assert.False(Lang.English);
        Assert.Equal("%80", Lang.Percent(79.6));
        int changed = 0;
        Lang.Changed += () => changed++;
        Lang.Use("en");
        Lang.Use("en");
        Assert.Equal(1, changed);
        Assert.Equal("80%", Lang.Percent(79.6));
        Assert.Equal("çevrilmemiş", Lang.T("çevrilmemiş"));
        Assert.Equal("22 December Tuesday", new DateTime(2026, 12, 22).ToString("d MMMM dddd", Lang.Culture));
    }

    [Fact]
    public void EveryTextInTheSourceHasAnEnglishVersion()
    {
        var src = Path.Combine(Path.GetDirectoryName(Here())!, "..", "..", "src");
        var used = new SortedSet<string>();
        foreach (var file in Directory.EnumerateFiles(src, "*.*", SearchOption.AllDirectories))
        {
            if (Regex.IsMatch(file, @"[\\/](obj|bin)[\\/]")) continue;
            if (file.EndsWith(".cs"))
                foreach (Match m in Regex.Matches(File.ReadAllText(file), @"Lang\.[TF]\(""((?:[^""\\]|\\.)*)"""))
                    used.Add(Regex.Unescape(m.Groups[1].Value));
            else if (file.EndsWith(".xaml"))
                foreach (Match m in Regex.Matches(File.ReadAllText(file), @"\{\w+:T '((?:[^'\\]|\\.)*)'\}"))
                    used.Add(System.Net.WebUtility.HtmlDecode(m.Groups[1].Value.Replace("\\'", "'")));
        }
        Assert.Empty(used.Where(t => !Lang.EnglishTexts.ContainsKey(t)));
    }

    [Fact]
    public void PlaceholdersMatch()
    {
        static string Holes(string s) => string.Join(",", Regex.Matches(s, @"\{\d+").Select(m => m.Value).Distinct().Order());
        Assert.Empty(Lang.EnglishTexts.Where(p => Holes(p.Key) != Holes(p.Value)));
    }

    [Fact]
    public void TablesAgreeOnSharedTexts()
    {
        var all = new[] { "Shell", "Pages", "Texts", "SideProjects", "SideFiles", "SideToday" }.SelectMany(name => (IReadOnlyDictionary<string, string>)typeof(Lang)
            .GetProperty(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!);
        Assert.Empty(all.GroupBy(p => p.Key).Where(g => g.Select(p => p.Value).Distinct().Count() > 1)
            .Select(g => g.Key + ": " + string.Join(" / ", g.Select(p => p.Value))));
    }

    static string Here([CallerFilePath] string path = "") => path;
}
