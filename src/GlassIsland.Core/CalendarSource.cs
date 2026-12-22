namespace GlassIsland.Core;

public sealed class CalendarSource
{
    public bool IsUrl { get; }
    public string Location { get; }
    public string Label { get; }

    CalendarSource(bool isUrl, string location, string label) =>
        (IsUrl, Location, Label) = (isUrl, location, label);

    public override string ToString() => Label;

    public static bool TryParse(string text, out CalendarSource? source)
    {
        source = null;
        if (string.IsNullOrWhiteSpace(text)) return false;
        text = text.Trim();
        if (text.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase)) text = "https://" + text[9..];
        if (text.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
            Uri.TryCreate(text, UriKind.Absolute, out var url) && url.IsWellFormedOriginalString())
        {
            source = new(true, text, url.Host);
            return true;
        }

        if (text.Length >= 2 && text[0] == '"' && text[^1] == '"') text = text[1..^1];
        if (!Path.IsPathFullyQualified(text) || text.StartsWith(@"\\") || text.StartsWith("//") ||
            text.StartsWith(@"/\") || text.StartsWith(@"\/") || text.IndexOfAny(Path.GetInvalidPathChars()) >= 0 ||
            text[2..].IndexOfAny([':', '*', '?']) >= 0 ||
            !Path.GetExtension(text).Equals(".ics", StringComparison.OrdinalIgnoreCase)) return false;
        source = new(false, text, Path.GetFileName(text));
        return true;
    }
}
