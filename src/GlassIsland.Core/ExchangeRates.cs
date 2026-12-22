using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace GlassIsland.Core;

public sealed class ExchangeRates
{
    readonly Dictionary<string, double> _try = new(StringComparer.OrdinalIgnoreCase) { ["TRY"] = 1 };
    public DateTime Date { get; private init; }

    public static ExchangeRates? Parse(string xml)
    {
        if (string.IsNullOrWhiteSpace(xml)) return null;
        try
        {
            using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            var root = XDocument.Load(reader).Root;
            if (root == null || !DateTime.TryParseExact((string?)root.Attribute("Tarih"), "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return null;
            var result = new ExchangeRates { Date = date };
            foreach (var item in root.Elements("Currency"))
            {
                var code = ((string?)item.Attribute("Kod") ?? (string?)item.Attribute("CurrencyCode"))?.Trim();
                if (string.IsNullOrEmpty(code)) continue;
                var unit = Read(item.Element("Unit")) ?? 1;
                var buy = Read(item.Element("ForexBuying"));
                var sell = Read(item.Element("ForexSelling"));
                var rate = buy.HasValue && sell.HasValue ? (buy.Value + sell.Value) / 2 : buy ?? sell;
                if (unit > 0 && rate > 0 && double.IsFinite(rate.Value)) result._try[code] = rate.Value / unit;
            }
            return result._try.Count > 1 ? result : null;
        }
        catch (Exception e) when (e is XmlException or InvalidOperationException or ArgumentException) { return null; }
    }

    static double? Read(XElement? element) => double.TryParse(element?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value > 0 ? value : null;
    public bool Knows(string code) => _try.ContainsKey(code);
    public double? Convert(double amount, string from, string to)
    {
        if (!double.IsFinite(amount) || !_try.TryGetValue(from, out var a) || !_try.TryGetValue(to, out var b)) return null;
        var value = amount * a / b;
        return double.IsFinite(value) ? value : null;
    }
}
