using System.Globalization;

namespace GlassIsland.Core;

public static class TokenFormatter
{
    public static string Format(long tokens)
    {
        var inv = CultureInfo.InvariantCulture;
        if (tokens < 1000) return tokens.ToString(inv);
        if (tokens < 999_950) return (tokens / 1000.0).ToString("0.#", inv) + "K";
        return (tokens / 1_000_000.0).ToString("0.#", inv) + "M";
    }
}
