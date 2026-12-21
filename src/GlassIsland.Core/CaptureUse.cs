namespace GlassIsland.Core;

/// <summary>Mikrofonu ve kamerayı şu an kullanan uygulamalar.</summary>
public sealed record CaptureUse(IReadOnlyList<string> Microphone, IReadOnlyList<string> Camera)
{
    public static readonly CaptureUse None = new([], []);
    public bool Any => Microphone.Count + Camera.Count > 0;

    public string Describe() => string.Join("\n", new[] { Line("Mikrofon", Microphone), Line("Kamera", Camera) }.OfType<string>());

    static string? Line(string device, IReadOnlyList<string> apps) =>
        apps.Count == 0 ? null : $"{device}: {string.Join(", ", apps.Distinct(StringComparer.OrdinalIgnoreCase))}";

    /// <summary>Windows'un izin kaydındaki anahtar: masaüstü uygulamasında '\' yerine '#' konmuş yol, mağaza uygulamasında paket adı.</summary>
    public static string AppName(string key, bool packaged)
    {
        if (packaged) return key.Split('_')[0].Split('.').Last();
        var file = key.Split('#').Last();
        return file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? file[..^4] : file;
    }
}
