using System.Globalization;
using System.Text.Json;

namespace GlassIsland.Core;

public sealed record ClockCity(string Name, string ZoneId, params string[] Aliases);

public static class WorldClock
{
    public static IReadOnlyList<ClockCity> Cities { get; } = new ClockCity[]
    {
        new("İstanbul", "Europe/Istanbul"),
        new("Ankara", "Europe/Istanbul"),
        new("İzmir", "Europe/Istanbul"),
        new("Londra", "Europe/London", "London"),
        new("Paris", "Europe/Paris"),
        new("Berlin", "Europe/Berlin"),
        new("Roma", "Europe/Rome", "Rome"),
        new("Madrid", "Europe/Madrid"),
        new("Barselona", "Europe/Madrid", "Barcelona"),
        new("Lizbon", "Europe/Lisbon", "Lisbon"),
        new("Amsterdam", "Europe/Amsterdam"),
        new("Brüksel", "Europe/Brussels", "Brussels"),
        new("Zürih", "Europe/Zurich", "Zurich"),
        new("Viyana", "Europe/Vienna", "Vienna", "Wien"),
        new("Prag", "Europe/Prague", "Prague"),
        new("Varşova", "Europe/Warsaw", "Warsaw"),
        new("Atina", "Europe/Athens", "Athens"),
        new("Kiev", "Europe/Kyiv", "Kyiv"),
        new("Moskova", "Europe/Moscow", "Moscow"),
        new("Stockholm", "Europe/Stockholm"),
        new("Oslo", "Europe/Oslo"),
        new("Kopenhag", "Europe/Copenhagen", "Copenhagen"),
        new("Helsinki", "Europe/Helsinki"),
        new("Dublin", "Europe/Dublin"),
        new("New York", "America/New_York", "NYC", "New York City"),
        new("Washington", "America/New_York", "Washington DC"),
        new("Boston", "America/New_York"),
        new("Miami", "America/New_York"),
        new("Şikago", "America/Chicago", "Chicago"),
        new("Denver", "America/Denver"),
        new("Los Angeles", "America/Los_Angeles", "LA"),
        new("San Francisco", "America/Los_Angeles", "SF"),
        new("Seattle", "America/Los_Angeles"),
        new("Toronto", "America/Toronto"),
        new("Vancouver", "America/Vancouver"),
        new("Meksiko", "America/Mexico_City", "Mexico City"),
        new("São Paulo", "America/Sao_Paulo"),
        new("Rio de Janeiro", "America/Sao_Paulo"),
        new("Buenos Aires", "America/Argentina/Buenos_Aires"),
        new("Lima", "America/Lima"),
        new("Honolulu", "Pacific/Honolulu"),
        new("Kahire", "Africa/Cairo", "Cairo"),
        new("Nairobi", "Africa/Nairobi"),
        new("Johannesburg", "Africa/Johannesburg"),
        new("Lagos", "Africa/Lagos"),
        new("Bakü", "Asia/Baku"),
        new("Tiflis", "Asia/Tbilisi", "Tbilisi"),
        new("Dubai", "Asia/Dubai"),
        new("Riyad", "Asia/Riyadh", "Riyadh"),
        new("Tahran", "Asia/Tehran", "Tehran"),
        new("Delhi", "Asia/Kolkata", "Yeni Delhi", "New Delhi"),
        new("Mumbai", "Asia/Kolkata", "Bombay"),
        new("Bangkok", "Asia/Bangkok"),
        new("Singapur", "Asia/Singapore", "Singapore"),
        new("Hong Kong", "Asia/Hong_Kong"),
        new("Pekin", "Asia/Shanghai", "Beijing"),
        new("Şanghay", "Asia/Shanghai", "Shanghai"),
        new("Seul", "Asia/Seoul", "Seoul"),
        new("Tokyo", "Asia/Tokyo"),
        new("Sidney", "Australia/Sydney", "Sydney"),
        new("Melbourne", "Australia/Melbourne"),
        new("Auckland", "Pacific/Auckland"),
    };

    static string Key(string text) => new(text.Trim().Normalize(System.Text.NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
        .Select(c => c == 'ı' ? 'I' : char.ToUpperInvariant(c)).ToArray());

    static readonly Dictionary<string, ClockCity> Names = Cities
        .SelectMany(city => city.Aliases.Prepend(city.Name).Select(name => (Name: Key(name), City: city)))
        .ToDictionary(pair => pair.Name, pair => pair.City);

    public static ClockCity? Find(string text)
    {
        var key = Key(text);
        if (key.Length == 0) return null;
        if (Names.TryGetValue(key, out var exact)) return exact;
        var matches = Names.Where(pair => pair.Key.StartsWith(key, StringComparison.Ordinal))
            .Select(pair => pair.Value).Distinct().Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    public static (string Time, string Difference, string Day) Describe(ClockCity city, DateTime utcNow, TimeZoneInfo local)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(city.ZoneId);
        var there = TimeZoneInfo.ConvertTimeFromUtc(utcNow, zone);
        var here = TimeZoneInfo.ConvertTimeFromUtc(utcNow, local);
        var delta = there - here;
        var span = delta.Duration();
        string difference = Lang.T("aynı saat");
        if (delta != TimeSpan.Zero)
        {
            difference = delta > TimeSpan.Zero ? "+" : "-";
            if (span.TotalHours >= 1) difference += Lang.F("{0} sa", (int)span.TotalHours);
            if (span.Minutes != 0) difference += (span.TotalHours >= 1 ? " " : "") + Lang.F("{0} dk", span.Minutes);
        }
        string day = there.Date > here.Date ? Lang.T("yarın") : there.Date < here.Date ? Lang.T("dün") : "";
        return (there.ToString("HH:mm", CultureInfo.InvariantCulture), difference, day);
    }

    internal static ClockCity? Saved(string name) => Names.GetValueOrDefault(Key(name));
}

public sealed class ClockList
{
    public const int Max = 6;
    readonly string _file;
    readonly List<ClockCity> _items = new();
    bool _unreadable;

    public event Action? Changed;
    public IReadOnlyList<ClockCity> Items => _items;
    public static string DefaultPath => Path.Combine(Path.GetDirectoryName(AppSettings.DefaultPath)!, "clocks.json");

    public ClockList(string file)
    {
        _file = Path.GetFullPath(file);
        try
        {
            if (File.Exists(file) && JsonSerializer.Deserialize<string?[]>(File.ReadAllText(file)) is { } saved)
                _items.AddRange(saved.OfType<string>().Select(WorldClock.Saved).OfType<ClockCity>().Distinct().Take(Max));
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { _unreadable = true; }
    }

    public bool Add(string text)
    {
        if (_items.Count >= Max || WorldClock.Find(text) is not { } city || _items.Contains(city)) return false;
        _items.Insert(0, city);
        Save();
        return true;
    }

    public void Remove(ClockCity city)
    {
        if (_items.Remove(city)) Save();
    }

    void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            if (_unreadable && File.Exists(_file)) File.Copy(_file, _file + ".bozuk", overwrite: true);
            _unreadable = false;
            var temp = _file + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(_items.Select(city => city.Name)));
            File.Move(temp, _file, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* saatler bu oturumda durur */ }
        Changed?.Invoke();
    }
}
