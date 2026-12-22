using GlassIsland.Core;

namespace GlassIsland.Core.Tests;

public class QuickAnswerTests
{
    static readonly ExchangeRates Rates = ExchangeRates.Parse("""
        <Tarih_Date Tarih="22.12.2026" Date="12/22/2026">
          <Currency Kod="USD"><Unit>1</Unit><ForexBuying>49</ForexBuying><ForexSelling>51</ForexSelling></Currency>
          <Currency Kod="EUR"><Unit>1</Unit><ForexBuying>60</ForexBuying><ForexSelling></ForexSelling></Currency>
          <Currency Kod="GBP"><Unit>1</Unit><ForexBuying>70</ForexBuying><ForexSelling>70</ForexSelling></Currency>
          <Currency Kod="JPY"><Unit>100</Unit><ForexBuying>30</ForexBuying><ForexSelling>30</ForexSelling></Currency>
        </Tarih_Date>
        """)!;

    [Theory]
    [InlineData("=0.1+0.2=", "0,3")]
    [InlineData("2^3^2", "512")]
    [InlineData("-2^2", "-4")]
    [InlineData("2*-3", "-6")]
    [InlineData("250*1,2", "300")]
    [InlineData("12x3", "36")]
    [InlineData("(1+2)*3", "9")]
    [InlineData("200*%18", "36")]
    [InlineData("200 + 18%", "236")]
    [InlineData("200 - %18", "164")]
    [InlineData("250'nin %20'si", "50")]
    [InlineData("250 nin %20 si", "50")]
    [InlineData("1.234,56+1", "1.235,56")]
    [InlineData("1.250.000/2", "625.000")]
    [InlineData("1.234*2", "2,468")]
    [InlineData("sqrt(81)", "9")]
    [InlineData("karekök(2)", "1,414213562")]
    [InlineData("sin(30)", "0,5")]
    [InlineData("sin(180)", "0")]
    [InlineData("2*pi", "6,283185307")]
    [InlineData("10/4", "2,5")]
    [InlineData("0,1-0,1", "0")]
    public void Calculates(string query, string expected) => Assert.Equal(expected, QuickAnswers.For(query, null)?.Text);

    [Theory]
    [InlineData("50 km", "31,07 mil")]
    [InlineData("50km mil", "31,07 mil")]
    [InlineData("50 KM kaç mil", "31,07 mil")]
    [InlineData("50 km'yi mile", "31,07 mil")]
    [InlineData("1,27 cm in", "0,5 inç")]
    [InlineData("10 in cm", "25,4 cm")]
    [InlineData("10 cm in inç", "3,94 inç")]
    [InlineData("inç kaç cm", "2,54 cm")]
    [InlineData("5 ft to m", "1,52 m")]
    [InlineData("72 f c", "22,22 °C")]
    [InlineData("-40 °C", "-40 °F")]
    [InlineData("0 kelvin c", "-273,15 °C")]
    [InlineData("100 km/s mph", "62,14 mph")]
    [InlineData("5 dönüm", "5.000 m²")]
    [InlineData("3 gün dk", "4.320 dk")]
    [InlineData("2048 mb gb", "2 GB")]
    [InlineData("10 pound kg", "4,54 kg")]
    [InlineData("1 mm km", "0,000001 km")]
    public void ConvertsUnits(string query, string expected) => Assert.Equal(expected, QuickAnswers.For(query, Rates)?.Text);

    [Theory]
    [InlineData("100 usd", "5.000 TL", "100 USD · TCMB 22.12.2026")]
    [InlineData("$100", "5.000 TL", "100 USD · TCMB 22.12.2026")]
    [InlineData("100$", "5.000 TL", "100 USD · TCMB 22.12.2026")]
    [InlineData("100 usd to try", "5.000 TL", "100 USD · TCMB 22.12.2026")]
    [InlineData("1500 tl", "30 USD", "1.500 TL · TCMB 22.12.2026")]
    [InlineData("1500 TL'yi dolara", "30 USD", "1.500 TL · TCMB 22.12.2026")]
    [InlineData("60 sterlin kaç euro", "70 EUR", "60 GBP · TCMB 22.12.2026")]
    [InlineData("10 pound", "700 TL", "10 GBP · TCMB 22.12.2026")]
    [InlineData("1 yen", "0,3 TL", "1 JPY · TCMB 22.12.2026")]
    [InlineData("dolar kaç tl", "50 TL", "1 USD · TCMB 22.12.2026")]
    public void ConvertsMoney(string query, string text, string detail)
    {
        Assert.True(QuickAnswers.NeedsRates(query));
        Assert.Null(QuickAnswers.For(query, null));
        var answer = QuickAnswers.For(query, Rates);
        Assert.Equal((text, detail), (answer?.Text, answer?.Detail));
    }

    [Theory]
    [InlineData("2026")]
    [InlineData("%18")]
    [InlineData("-5")]
    [InlineData("chrome")]
    [InlineData("7-zip")]
    [InlineData("e")]
    [InlineData("pi")]
    [InlineData("log")]
    [InlineData("sin")]
    [InlineData("dolar")]
    [InlineData("km")]
    [InlineData("word to pdf")]
    [InlineData("5+")]
    [InlineData("(5+2")]
    [InlineData("5 5")]
    [InlineData("22.12.2026")]
    [InlineData("22/12/2026")]
    [InlineData("1/0")]
    [InlineData("tan(90)")]
    [InlineData("sqrt(-1)")]
    [InlineData("50 km kg")]
    [InlineData("50 km dolar")]
    [InlineData("50 km km")]
    [InlineData("100 usd usd")]
    [InlineData("")]
    public void EverythingElseIsNotAQuestion(string query)
    {
        Assert.Null(QuickAnswers.For(query, Rates));
        Assert.False(QuickAnswers.NeedsRates(query));
    }

    [Fact]
    public void LongOrDeepInputIsRefused()
    {
        Assert.Null(QuickAnswers.For("1+" + new string('1', 100), null));
        Assert.Null(QuickAnswers.For(new string('(', 48) + "1+1" + new string(')', 48), null));
        Assert.Null(QuickAnswers.For("1" + new string('-', 90) + "1", null));
    }

    [Fact]
    public void CopiesThePlainNumber()
    {
        var answer = QuickAnswers.For("1234567,5*1", null)!;
        Assert.Equal(("1.234.567,5", "1234567,5*1", "1234567,5"), (answer.Text, answer.Detail, answer.Copy));
    }
}
