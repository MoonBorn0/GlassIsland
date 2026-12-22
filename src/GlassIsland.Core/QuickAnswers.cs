using System.Globalization;
using System.Text.RegularExpressions;

namespace GlassIsland.Core;

/// <param name="Text">Sonuç, ör. "31,07 mil".</param>
/// <param name="Detail">Neyin sonucu, ör. "50 km".</param>
/// <param name="Copy">Panoya giden yalın sayı, ör. "31,07".</param>
public sealed record QuickAnswer(string Text, string Detail, string Copy);

/// <summary>Başlatıcıya yazılan hesap, birim ve döviz sorularını yanıtlar; soru değilse null.</summary>
public static class QuickAnswers
{
    const int MaxLength = 100;
    static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    static readonly Dictionary<string, string> Currencies = new()
    {
        ["$"] = "USD", ["DOLAR"] = "USD", ["DOLARA"] = "USD", ["DOLLAR"] = "USD", ["DOLLARS"] = "USD",
        ["€"] = "EUR", ["EURO"] = "EUR", ["EUROYA"] = "EUR", ["AVRO"] = "EUR",
        ["£"] = "GBP", ["STERLIN"] = "GBP", ["POUND"] = "GBP", ["POUNDS"] = "GBP",
        ["₺"] = "TRY", ["TL"] = "TRY", ["LIRA"] = "TRY", ["LIRAYA"] = "TRY",
        ["FRANK"] = "CHF", ["YEN"] = "JPY", ["RUBLE"] = "RUB", ["MANAT"] = "AZN", ["RIYAL"] = "SAR", ["DIRHEM"] = "AED", ["YUAN"] = "CNY",
    };
    static readonly HashSet<string> Codes = new("TRY USD EUR GBP CHF JPY RUB AZN SAR AED AUD DKK SEK CAD KWD NOK RON CNY PKR QAR KRW KZT".Split(' '));

    static string? Currency(string name) => Currencies.GetValueOrDefault(name) ?? (Codes.Contains(name) ? name : null);

    public static QuickAnswer? For(string query, ExchangeRates? rates)
    {
        if (string.IsNullOrWhiteSpace(query) || query.Length > MaxLength) return null;
        var text = LauncherSearch.Fold(query.Trim());
        if (ParseConversion(text) is not { } c) return Calculate(query.Trim(), text);
        if (c.FromUnit != null)
        {
            double result = c.FromUnit.To(c.ToUnit!, c.Amount);
            return double.IsFinite(result) ? new($"{Rounded(result)} {c.ToUnit!.Display}", $"{Exact(c.Amount)} {c.FromUnit.Display}", Rounded(result, plain: true)) : null;
        }
        if (rates?.Convert(c.Amount, c.From!, c.To!) is not { } money) return null;
        return new($"{Rounded(money)} {Label(c.To!)}", $"{Exact(c.Amount)} {Label(c.From!)} · TCMB {rates.Date.ToString("dd.MM.yyyy", Tr)}", Rounded(money, plain: true));
        static string Label(string code) => code == "TRY" ? "TL" : code;
    }

    /// <summary>Döviz sorusu: yanıt için kurlar gerekir.</summary>
    public static bool NeedsRates(string query) =>
        !string.IsNullOrWhiteSpace(query) && query.Length <= MaxLength && ParseConversion(LauncherSearch.Fold(query.Trim())) is { From: not null };

    // ---------- Çevirme ----------

    sealed record Conversion(double Amount, Unit? FromUnit = null, Unit? ToUnit = null, string? From = null, string? To = null);

    static Conversion? ParseConversion(string text)
    {
        text = Regex.Replace(text, "[$€£₺]", " $0 ");
        text = Regex.Replace(text, "->|→|=", " KAC ");
        text = Regex.Replace(text, @"(?<=\p{L})['’]\p{L}+", ""); // km'yi, TL'ye
        text = Regex.Replace(text, @"(?<=^\s*-?[\d.,]*\d)(?=[\p{L}°])", " "); // 50km
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        double? amount = null;
        // Sayı başta ya da para simgesinden sonra: "50 km", "$ 100".
        for (int i = 0; i < Math.Min(2, words.Count) && amount == null; i++)
            if (Number(words[i]) is { } n && (i == 0 || Currency(words[0]) != null))
            {
                amount = n;
                words.RemoveAt(i);
            }
        // "in" hem inç hem İngilizce bağlaç: yalnızca iki adın arasındayken bağlaçtır.
        bool asked = words.Count == 3 && words[1] == "IN";
        if (asked) words.RemoveAt(1);
        asked |= words.RemoveAll(w => w is "KAC" or "TO" or "OLARAK" or "CINSINDEN") > 0;
        if (words.Count is not (1 or 2) || amount == null && !(asked && words.Count == 2)) return null;

        double value = amount ?? 1;
        string from = words[0], to = words.Count == 2 ? words[1] : "";
        if (words.Count == 2 && UnitTable.Find(from) is { } a && UnitTable.Find(to) is { } b)
            return a.Category == b.Category && a != b ? new(value, a, b) : null;
        if (Currency(from) is { } source && (to == "" ? source == "TRY" ? "USD" : "TRY" : Currency(to)) is { } target)
            return source == target ? null : new(value, From: source, To: target);
        return to == "" && UnitTable.Find(from) is { } unit ? new(value, unit, UnitTable.Find(unit.Other)) : null;
    }

    /// <summary>Virgül de nokta da ondalık ayırıcıdır; üçlü gruplar ("1.250.000", "1.234,56") binliktir.</summary>
    static double? Number(string text)
    {
        if (Regex.IsMatch(text, @"^-?\d{1,3}(\.\d{3}){2,}$") || Regex.IsMatch(text, @"^-?\d{1,3}(\.\d{3})+,\d+$")) text = text.Replace(".", "");
        else if (Regex.IsMatch(text, @"^-?\d{1,3}(,\d{3})+\.\d+$")) text = text.Replace(",", "");
        else if (!Regex.IsMatch(text, @"^-?(\d+([.,]\d+)?|[.,]\d+)$")) return null;
        return double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && double.IsFinite(value) ? value : null;
    }

    // ---------- Yazım ----------

    /// <summary>Büyük sayılarda iki basamak, 1'den küçüklerde dört anlamlı basamak.</summary>
    static string Rounded(double value, bool plain = false) =>
        Exact(Math.Abs(value) >= 1 || value == 0 ? Math.Round(value, 2, MidpointRounding.AwayFromZero) : Significant(value, 4), plain);

    static double Significant(double value, int digits) =>
        double.Parse(value.ToString("G" + digits, CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    static string Exact(double value, bool plain = false)
    {
        value = Significant(value, 10);
        if (value != 0 && Math.Abs(value) is >= 1e15 or < 1e-9) return value.ToString("G10", Tr);
        return ((decimal)value).ToString((plain ? "0" : "#,##0") + ".##################", Tr);
    }

    // ---------- Hesap makinesi ----------

    static QuickAnswer? Calculate(string shown, string text)
    {
        text = text.TrimStart('=').TrimEnd('=', ' ');
        if (Regex.IsMatch(text, @"^\s*\d{1,2}([./-])\d{1,2}\1\d{2,4}\s*$")) return null; // tarih
        // 250'nin %20'si
        text = Regex.Replace(text, @"^\s*([\d.,]+)\s*['’]?\s*N?[IU]N\s+%\s*([\d.,]+)\s*(['’]?\s*S?[IU])?\s*$", "$1*%$2");
        var parser = new Parser(text);
        if (parser.Run() is not { } value || !double.IsFinite(value)) return null;
        if (Math.Abs(value) < 1e-14) value = 0; // sin(180)
        return new(Exact(value), shown.Trim('=', ' '), Exact(value, plain: true));
    }

    /// <summary>Toplama, çarpma, üs, yüzde, parantez ve birkaç işlev. Hata olursa null.</summary>
    sealed class Parser(string text)
    {
        const int MaxDepth = 40;
        int _at, _depth;
        bool _failed, _worked;

        public double? Run()
        {
            double value = Sum();
            Skip();
            // Yalnızca sayı ya da "pi" yazmak soru değildir.
            return _failed || !_worked || _at < text.Length ? null : value;
        }

        double Fail() { _failed = true; return 0; }
        void Skip() { while (_at < text.Length && text[_at] == ' ') _at++; }

        bool Take(string any)
        {
            Skip();
            if (_failed || _at >= text.Length || !any.Contains(text[_at])) return false;
            _at++;
            return true;
        }

        double Sum()
        {
            if (++_depth > MaxDepth) return Fail();
            var (value, _) = Product();
            while (true)
            {
                int sign = Take("+") ? 1 : Take("-−") ? -1 : 0;
                if (sign == 0) break;
                _worked = true;
                var (right, percent) = Product();
                value += sign * (percent ? value * right : right); // 200 + %18
            }
            _depth--;
            return value;
        }

        (double Value, bool Percent) Product()
        {
            var (value, percent) = Signed();
            while (true)
            {
                if (Take("*×X")) value *= Signed().Value;
                else if (Take("/÷"))
                {
                    double by = Signed().Value;
                    value = by == 0 ? Fail() : value / by;
                }
                else return (value, percent);
                _worked = true;
                percent = false;
            }
        }

        (double Value, bool Percent) Signed()
        {
            if (++_depth > MaxDepth) return (Fail(), false);
            var result = Take("-−") ? (-Signed().Value, false) : Take("+") ? Signed() : Percentage();
            _depth--;
            return result;
        }

        (double, bool) Percentage()
        {
            if (Take("%")) return (Power() / 100, true);
            double value = Power();
            return Take("%") ? (value / 100, true) : (value, false);
        }

        double Power()
        {
            double value = Atom();
            if (!Take("^")) return value;
            _worked = true;
            return Math.Pow(value, Signed().Value);
        }

        double Atom()
        {
            if (Take("(")) return Close(Sum());
            int start = _at;
            while (_at < text.Length && (char.IsAsciiDigit(text[_at]) || text[_at] is '.' or ',')) _at++;
            if (_at > start) return Number(text[start.._at]) ?? Fail();
            while (_at < text.Length && char.IsAsciiLetter(text[_at])) _at++;
            var name = text[start.._at];
            if (name == "PI") return Math.PI;
            if (name == "E") return Math.E;
            Func<double, double>? function = name switch
            {
                "SQRT" or "KAREKOK" or "KOK" => Math.Sqrt,
                "SIN" => x => Math.Sin(x * Math.PI / 180),
                "COS" => x => Math.Cos(x * Math.PI / 180),
                "TAN" => x => Math.Abs(Math.Cos(x * Math.PI / 180)) < 1e-12 ? double.NaN : Math.Tan(x * Math.PI / 180),
                "LOG" => Math.Log10,
                "LN" => Math.Log,
                "ABS" => Math.Abs,
                "ROUND" or "YUVARLA" => x => Math.Round(x, MidpointRounding.AwayFromZero),
                _ => null,
            };
            if (function == null || !Take("(")) return Fail();
            _worked = true;
            return function(Close(Sum()));
        }

        double Close(double value) => Take(")") ? value : Fail();
    }
}
