using System.Globalization;
using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class ExchangeRateTests
{
    const string Xml = """
        <Tarih_Date Tarih="22.12.2026" Date="12/22/2026"><Currency Kod="USD"><Unit>1</Unit><ForexBuying>51.3744</ForexBuying><ForexSelling>51.4670</ForexSelling></Currency><Currency Kod="JPY"><Unit>100</Unit><ForexBuying>34</ForexBuying><ForexSelling></ForexSelling></Currency><Currency Kod="EUR"><Unit>1</Unit><ForexBuying></ForexBuying><ForexSelling>60</ForexSelling></Currency></Tarih_Date>
        """;

    [Fact] public void ParsesMidRatesAndUnits()
    {
        var rates = ExchangeRates.Parse(Xml)!;
        Assert.Equal(new DateTime(2026, 12, 22), rates.Date);
        Assert.True(rates.Knows("USD"));
        Assert.Equal(51.4207, rates.Convert(1, "USD", "TRY")!.Value, 4);
        Assert.Equal(60, rates.Convert(1, "EUR", "TRY")!.Value, 8);
        Assert.Equal(0.34, rates.Convert(1, "JPY", "TRY")!.Value, 8);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<bad>")]
    [InlineData("<!DOCTYPE x [<!ENTITY e SYSTEM 'file:///x'>]><x>&e;</x>")]
    [InlineData("<Tarih_Date Tarih='bad'/>")]
    public void InvalidDataReturnsNull(string xml) => Assert.Null(ExchangeRates.Parse(xml));

    [Fact] public void UnknownCodesAndInvalidAmountsReturnNull()
    {
        var rates = ExchangeRates.Parse(Xml)!;
        Assert.Null(rates.Convert(1, "ABC", "TRY"));
        Assert.Null(rates.Convert(double.NaN, "USD", "TRY"));
        Assert.False(rates.Knows("ABC"));
    }
}
