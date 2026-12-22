using System.Xml.Linq;
using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class WifiNetworkTests
{
    static WifiNetwork Net(string ssid, int? signal, string? profile = null, bool connected = false) =>
        new(ssid, profile, signal, WifiSecurity.Password, connected);

    [Fact]
    public void Merge_keeps_one_row_per_network_with_the_strongest_signal_and_any_profile()
    {
        var rows = WifiNetworks.Merge([Net("ev", 40, "ev 2"), Net("ev", 80), Net("", 99), Net("uzak", 10, "uzak", true)]);
        Assert.Equal(["uzak", "ev"], rows.Select(r => r.Ssid));
        Assert.Equal((80, "ev 2"), (rows[1].Signal!.Value, rows[1].Profile));
        Assert.True(rows[0].Connected);
    }

    [Fact]
    public void Saved_lists_the_connected_network_first_and_only_once()
    {
        var rows = WifiNetworks.Saved(["z", "okul", "a "], Net("okul", 80, "okul", true));
        Assert.Equal(["okul", "a ", "z"], rows.Select(r => r.Ssid));
        Assert.Equal("a ", rows[1].Profile);
        Assert.Null(rows[1].Signal);
        Assert.Equal(["a"], WifiNetworks.Saved(["a"], null).Select(r => r.Ssid));
    }

    [Fact]
    public void ProfileXml_round_trips_special_characters()
    {
        XNamespace ns = "http://www.microsoft.com/networking/WLAN/profile/v1";
        var root = XElement.Parse(WifiNetworks.ProfileXml("A&ğ", "p<&\"assword", "WPA2PSK"));
        Assert.Equal(ns + "WLANProfile", root.Name);
        Assert.Equal("A&ğ", root.Element(ns + "name")!.Value);
        Assert.Equal("4126C49F", root.Descendants(ns + "hex").Single().Value);
        Assert.Equal("p<&\"assword", root.Descendants(ns + "keyMaterial").Single().Value);
        Assert.Equal("passPhrase", root.Descendants(ns + "keyType").Single().Value);
        Assert.Equal("AES", root.Descendants(ns + "encryption").Single().Value);
    }

    [Fact]
    public void ProfileXml_for_an_open_network_has_no_key()
    {
        var xml = WifiNetworks.ProfileXml("kafe", null, "open");
        Assert.Contains("<encryption>none</encryption>", xml);
        Assert.DoesNotContain("sharedKey", xml);
    }

    [Fact]
    public void WithPassword_changes_only_the_key()
    {
        var old = WifiNetworks.ProfileXml("ev", "eskisifre", "WPA3SAE").Replace("<protected>false", "<protected>true").Replace(">auto<", ">manual<");
        Assert.Equal(WifiNetworks.ProfileXml("ev", "yenisifre", "WPA3SAE").Replace(">auto<", ">manual<"), WifiNetworks.WithPassword(old, "yenisifre"));
    }

    [Theory]
    [InlineData("1234567", false)]
    [InlineData("12345678", true)]
    [InlineData(null, false)]
    public void Password_length_is_checked(string? password, bool valid) => Assert.Equal(valid, WifiNetworks.ValidPassword(password));

    [Fact]
    public void A_64_character_password_must_be_a_hex_key()
    {
        Assert.True(WifiNetworks.ValidPassword(new string('a', 64)));
        Assert.False(WifiNetworks.ValidPassword(new string('z', 64)));
    }

    [Theory]
    [InlineData(false, 1, WifiSecurity.Open, "open")]
    [InlineData(true, 10, WifiSecurity.Open, "OWE")]
    [InlineData(true, 7, WifiSecurity.Password, "WPA2PSK")]
    [InlineData(true, 9, WifiSecurity.Password, "WPA3SAE")]
    [InlineData(true, 6, WifiSecurity.Enterprise, "")]
    public void Describe_maps_the_windows_algorithm(bool secured, int algorithm, WifiSecurity security, string auth) =>
        Assert.Equal((security, auth), WifiNetworks.Describe(secured, algorithm));

    [Fact]
    public void Password_errors_are_told_apart_from_other_failures()
    {
        Assert.True(WifiNetworks.IsPasswordError(0x48014));
        Assert.False(WifiNetworks.IsPasswordError(0x38014)); // ağ menzilde değil
    }
}
