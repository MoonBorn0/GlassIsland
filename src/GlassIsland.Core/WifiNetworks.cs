using System.Text;
using System.Xml.Linq;

namespace GlassIsland.Core;

public enum WifiSecurity { Open, Password, Enterprise }

/// <param name="Profile">Windows'ta kayıtlı profil adı; ağ kayıtlı değilse null.</param>
/// <param name="Signal">Sinyal yüzdesi; bilinmiyorsa null (ör. konum kapalıyken yalnızca kayıtlı ağlar listelenir).</param>
/// <param name="Auth">Yeni profil yazarken kullanılacak kimlik doğrulama adı (WPA2PSK, WPA3SAE…).</param>
public sealed record WifiNetwork(string Ssid, string? Profile, int? Signal, WifiSecurity Security, bool Connected, string Auth = "WPA2PSK");

public static class WifiNetworks
{
    static readonly XNamespace Ns = "http://www.microsoft.com/networking/WLAN/profile/v1";

    /// <summary>Taramadaki satırları ağ başına bire indirir: önce bağlı olan, sonra güçlüden zayıfa.</summary>
    public static IReadOnlyList<WifiNetwork> Merge(IEnumerable<WifiNetwork> found) =>
        found.Where(n => n.Ssid.Length > 0).GroupBy(n => n.Ssid)
            .Select(g => g.MaxBy(n => n.Signal ?? -1)! with
            {
                Profile = g.FirstOrDefault(n => n.Connected)?.Profile ?? g.Select(n => n.Profile).FirstOrDefault(p => p != null),
                Connected = g.Any(n => n.Connected)
            })
            .OrderByDescending(n => n.Connected).ThenByDescending(n => n.Signal ?? -1)
            .ThenBy(n => n.Ssid, StringComparer.CurrentCultureIgnoreCase).ToArray();

    /// <summary>Tarama yapılamıyorken: bağlı ağ ve kayıtlı profiller.</summary>
    public static IReadOnlyList<WifiNetwork> Saved(IEnumerable<string> profiles, WifiNetwork? connected) =>
        Merge(profiles.Where(p => p != connected?.Profile)
            .Select(p => new WifiNetwork(p, p, null, WifiSecurity.Password, false))
            .Concat(connected == null ? [] : [connected]));

    /// <summary>Windows'un DOT11_AUTH_ALGORITHM değerinden güvenlik türü ve profildeki adı.</summary>
    public static (WifiSecurity Security, string Auth) Describe(bool secured, int algorithm) => algorithm switch
    {
        10 => (WifiSecurity.Open, "OWE"),
        _ when !secured => (WifiSecurity.Open, "open"),
        4 => (WifiSecurity.Password, "WPAPSK"),
        7 => (WifiSecurity.Password, "WPA2PSK"),
        9 => (WifiSecurity.Password, "WPA3SAE"),
        _ => (WifiSecurity.Enterprise, "")
    };

    public static bool ValidPassword(string? password) =>
        password is { Length: >= 8 and <= 63 } || password is { Length: 64 } && password.All(Uri.IsHexDigit);

    public static string ProfileXml(string ssid, string? password, string auth)
    {
        var security = new XElement(Ns + "security", new XElement(Ns + "authEncryption",
            new XElement(Ns + "authentication", auth),
            new XElement(Ns + "encryption", auth == "open" ? "none" : "AES"),
            new XElement(Ns + "useOneX", "false")));
        if (password != null)
            security.Add(new XElement(Ns + "sharedKey",
                new XElement(Ns + "keyType", password.Length == 64 ? "networkKey" : "passPhrase"),
                new XElement(Ns + "protected", "false"),
                new XElement(Ns + "keyMaterial", password)));
        return new XElement(Ns + "WLANProfile",
            new XElement(Ns + "name", ssid),
            new XElement(Ns + "SSIDConfig", new XElement(Ns + "SSID",
                new XElement(Ns + "hex", Convert.ToHexString(Encoding.UTF8.GetBytes(ssid))),
                new XElement(Ns + "name", ssid))),
            new XElement(Ns + "connectionType", "ESS"),
            new XElement(Ns + "connectionMode", "auto"),
            new XElement(Ns + "MSM", security)).ToString(SaveOptions.DisableFormatting);
    }

    /// <summary>Kayıtlı profilin yalnızca şifresini değiştirir; öbür ayarları (otomatik bağlanma vb.) kalır.</summary>
    public static string WithPassword(string profileXml, string password)
    {
        var root = XElement.Parse(profileXml);
        var key = root.Descendants(Ns + "sharedKey").First();
        key.Element(Ns + "keyType")!.Value = password.Length == 64 ? "networkKey" : "passPhrase";
        key.Element(Ns + "protected")!.Value = "false";
        key.Element(Ns + "keyMaterial")!.Value = password;
        return root.ToString(SaveOptions.DisableFormatting);
    }

    /// <summary>Bağlantı hatası yanlış şifreden mi (WLAN_REASON_CODE: PSK uyuşmazlığı, anahtar değişimi zaman aşımı, geçersiz anahtar).</summary>
    public static bool IsPasswordError(int reason) =>
        reason is 0x40003 or 0x40004 or 0x40016 or 0x40017 or 0x40018 or 0x4001D or 0x48004 or 0x48005 or 0x48012 or 0x48014;
}
