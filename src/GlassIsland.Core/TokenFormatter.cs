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

    /// <summary>En fazla 4 karakter: 950, 8.2K, 61K, 818K, 1.2M, 14M (küçük halkaya sığsın diye).</summary>
    public static string Compact(long tokens)
    {
        var inv = CultureInfo.InvariantCulture;
        if (tokens < 1000) return tokens.ToString(inv);
        if (tokens < 9_950) return (tokens / 1000.0).ToString("0.#", inv) + "K";
        if (tokens < 999_500) return Math.Round(tokens / 1000.0).ToString(inv) + "K";
        if (tokens < 9_950_000) return (tokens / 1_000_000.0).ToString("0.#", inv) + "M";
        return Math.Round(tokens / 1_000_000.0).ToString(inv) + "M";
    }
}
