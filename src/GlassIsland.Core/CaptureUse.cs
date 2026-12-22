namespace GlassIsland.Core;

/// <summary>Mikrofonu ve kamerayı şu an kullanan uygulamalar.</summary>
public sealed record CaptureUse(IReadOnlyList<string> Microphone, IReadOnlyList<string> Camera)
{
    public static readonly CaptureUse None = new([], []);
    public bool Any => Microphone.Count + Camera.Count > 0;

    public string Describe() => string.Join("\n", new[] { Line(Lang.T("Mikrofon"), Microphone), Line(Lang.T("Kamera"), Camera) }.OfType<string>());

    static string? Line(string device, IReadOnlyList<string> apps) =>
        apps.Count == 0 ? null : $"{device}: {string.Join(", ", apps.Distinct(StringComparer.OrdinalIgnoreCase))}";
}
