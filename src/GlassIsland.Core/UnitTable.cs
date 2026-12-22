namespace GlassIsland.Core;

/// <param name="Scale">Temel birime çevirmek için çarpan; ardından <paramref name="Offset"/> eklenir (sıcaklık).</param>
/// <param name="Other">Hedef yazılmadığında çevrilecek birim.</param>
internal sealed record Unit(string Category, string Display, double Scale, string Other, double Offset = 0)
{
    public double To(Unit target, double amount) => (amount * Scale + Offset - target.Offset) / target.Scale;
}

internal static class UnitTable
{
    // Adlar LauncherSearch.Fold ile katlanmış yazılır: büyük harf, işaretsiz ("INC" = inç, "GUN" = gün).
    static readonly Dictionary<string, Unit> Units = new();

    static UnitTable()
    {
        const double lb = 0.45359237, inch = 0.0254, kb = 1024;
        Add("uzunluk", "km", 1000, "MIL", "KM KILOMETRE KILOMETER KILOMETERS");
        Add("uzunluk", "m", 1, "FT", "M METRE METER METERS MT");
        Add("uzunluk", "cm", 0.01, "INC", "CM SANTIM SANTIMETRE CENTIMETER CENTIMETERS");
        Add("uzunluk", "mm", 0.001, "INC", "MM MILIMETRE MILLIMETER MILLIMETERS");
        Add("uzunluk", "mil", 1609.344, "KM", "MIL MILE MILES MI");
        Add("uzunluk", "yarda", 0.9144, "M", "YARDA YARD YARDS YD");
        Add("uzunluk", "ft", 0.3048, "M", "FT FIT FOOT FEET AYAK");
        Add("uzunluk", "inç", inch, "CM", "IN INC INCH INCHES");
        Add("kütle", "ton", 1000, "KG", "TON TONNE");
        Add("kütle", "kg", 1, "LB", "KG KILO KILOGRAM KILOGRAMS");
        Add("kütle", "g", 0.001, "OZ", "G GR GRAM GRAMS");
        Add("kütle", "mg", 1e-6, "G", "MG MILIGRAM");
        Add("kütle", "lb", lb, "KG", "LB LBS LIBRE POUND POUNDS");
        Add("kütle", "ons", lb / 16, "G", "OZ ONS OUNCE OUNCES");
        Add("sıcaklık", "°C", 1, "F", "C CELSIUS SANTIGRAT DERECE");
        Add("sıcaklık", "°F", 5 / 9.0, "C", "F FAHRENHEIT FAHRENHAYT", -160 / 9.0);
        Add("sıcaklık", "K", 1, "C", "KELVIN", -273.15);
        Add("hacim", "lt", 1, "GALON", "L LT LITRE LITER LITERS");
        Add("hacim", "ml", 0.001, "LT", "ML MILILITRE");
        Add("hacim", "galon", 3.785411784, "LT", "GALON GALLON GALLONS GAL");
        Add("hacim", "m³", 1000, "LT", "M3 METREKUP");
        Add("alan", "m²", 1, "DONUM", "M2 METREKARE");
        Add("alan", "km²", 1e6, "HEKTAR", "KM2 KILOMETREKARE");
        Add("alan", "dönüm", 1000, "M2", "DONUM");
        Add("alan", "hektar", 10000, "DONUM", "HEKTAR HECTARE HA");
        Add("alan", "ft²", 0.09290304, "M2", "FT2 SQFT");
        Add("alan", "acre", 4046.8564224, "DONUM", "ACRE ACRES AKR");
        // Türkçede "km/s" saatte kilometre demektir.
        Add("hız", "km/sa", 1, "MPH", "KM/S KM/SA KM/H KMH KPH");
        Add("hız", "m/s", 3.6, "KM/S", "M/S M/SN");
        Add("hız", "mph", 1.609344, "KM/S", "MPH");
        Add("hız", "knot", 1.852, "KM/S", "KNOT KNOTS KN");
        Add("süre", "sn", 1, "DK", "SN SANIYE SEC SECOND SECONDS");
        Add("süre", "dk", 60, "SAAT", "DK DAKIKA MIN MINUTE MINUTES");
        Add("süre", "saat", 3600, "DK", "SAAT HOUR HOURS");
        Add("süre", "gün", 86400, "SAAT", "GUN DAY DAYS");
        Add("süre", "hafta", 604800, "GUN", "HAFTA WEEK WEEKS");
        Add("veri", "bit", 1 / 8.0, "BAYT", "BIT BITS");
        Add("veri", "bayt", 1, "KB", "BYTE BYTES BAYT");
        Add("veri", "KB", kb, "MB", "KB KILOBAYT KILOBYTE");
        Add("veri", "MB", kb * kb, "GB", "MB MEGABAYT MEGABYTE");
        Add("veri", "GB", kb * kb * kb, "MB", "GB GIGABAYT GIGABYTE");
        Add("veri", "TB", kb * kb * kb * kb, "GB", "TB TERABAYT TERABYTE");
        Add("enerji", "kcal", 4.184, "KJ", "KCAL KALORI KILOKALORI");
        Add("enerji", "kJ", 1, "KCAL", "KJ KILOJUL");
        Add("basınç", "bar", 1, "PSI", "BAR");
        Add("basınç", "psi", 0.0689475729, "BAR", "PSI");
    }

    static void Add(string category, string display, double scale, string other, string names, double offset = 0)
    {
        var unit = new Unit(category, display, scale, other, offset);
        foreach (var name in names.Split(' ')) Units.Add(name, unit);
    }

    public static Unit? Find(string folded) => Units.GetValueOrDefault(folded.Replace("°", "").Replace('²', '2').Replace('³', '3'));
}
