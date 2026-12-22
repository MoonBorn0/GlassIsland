namespace GlassIsland.Core;

/// <summary>Bir dönemdeki token sayısı (önbellekten okunanlar hariç) ve fiyatı bilinen modeller için tahmini API maliyeti.</summary>
public record PeriodUsage(long Tokens, decimal? CostUsd)
{
    public static readonly PeriodUsage Zero = new(0, null);
}

/// <summary>Bir aracın bugün / son 7 gün / son 30 gün kullanımı.</summary>
public record SourceUsage(string Source, PeriodUsage Today, PeriodUsage Week, PeriodUsage Month, DateTime UpdatedAt)
{
    public PeriodUsage For(UsagePeriod period) => period switch
    {
        UsagePeriod.Week => Week,
        UsagePeriod.Month => Month,
        _ => Today,
    };
}

/// <summary>Anlık işlemci ve bellek kullanımı.</summary>
public record SystemStats(double CpuPercent, double MemoryPercent, double MemoryUsedGb, double MemoryTotalGb);

/// <summary>Model fiyatı, milyon token başına USD.</summary>
public record ModelPrice(decimal Input, decimal Output, decimal CacheRead)
{
    public decimal CacheWrite5m => Input * 1.25m;
    public decimal CacheWrite1h => Input * 2m;

    public decimal Cost(long input, long output, long cacheWrite5m, long cacheWrite1h, long cacheRead) =>
        (input * Input + output * Output + cacheWrite5m * CacheWrite5m + cacheWrite1h * CacheWrite1h + cacheRead * CacheRead) / 1_000_000m;
}

/// <summary>Claude API liste fiyatları (platform.claude.com/docs/en/about-claude/pricing, 2026-12-22).
/// Abonelikle kullanımda gerçek ücret değildir: "API'den ödeseydin" tahminidir. Bilinmeyen model → fiyat yok.</summary>
public static class ModelPrices
{
    // Önek eşleşmesi: daha uzun/özel önekler önce gelmeli (ör. "claude-opus-5-5" "claude-opus-5"ten önce).
    static readonly (string Prefix, ModelPrice Price)[] Table =
    [
        ("claude-fable-5-2", new(8m, 40m, 0.20m)),
        ("claude-mythos-5-2", new(8m, 40m, 0.20m)),
        ("claude-fable-5-1", new(10m, 50m, 0.25m)),
        ("claude-mythos-5-1", new(10m, 50m, 0.25m)),
        ("claude-fable-5", new(10m, 50m, 1m)),
        ("claude-mythos-5", new(10m, 50m, 1m)),
        ("claude-opus-5-6", new(4m, 20m, 0.20m)),
        ("claude-opus-5-5", new(4m, 20m, 0.20m)),
        ("claude-opus-5", new(5m, 25m, 0.50m)),
        ("claude-opus-4-8", new(5m, 25m, 0.50m)),
        ("claude-opus-4-7", new(5m, 25m, 0.50m)),
        ("claude-opus-4-6", new(5m, 25m, 0.50m)),
        ("claude-opus-4-5", new(5m, 25m, 0.50m)),
        ("claude-sonnet-5-6", new(2m, 10m, 0.10m)),
        ("claude-sonnet-5-5", new(2m, 10m, 0.10m)),
        ("claude-sonnet-5", new(2m, 10m, 0.20m)),
        ("claude-sonnet-4-6", new(3m, 15m, 0.30m)),
        ("claude-sonnet-4-5", new(3m, 15m, 0.30m)),
        ("claude-haiku-5-5", new(0.10m, 0.50m, 0.01m)), // 100K altı istem fiyatı
        ("claude-haiku-4-5", new(1m, 5m, 0.10m)),
    ];

    public static bool TryGet(string? model, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ModelPrice? price)
    {
        price = null;
        if (string.IsNullOrWhiteSpace(model)) return false;
        foreach (var (prefix, p) in Table)
            if (model.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) { price = p; return true; }
        return false;
    }
}

public static class UsageFormatter
{
    /// <summary>"$0,84" yerine sabit "$0.84"; 100$ üstü tam sayı.</summary>
    public static string Cost(decimal usd) => usd >= 100
        ? "$" + Math.Round(usd).ToString("0", System.Globalization.CultureInfo.InvariantCulture)
        : "$" + usd.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

    public static string PeriodName(UsagePeriod p) => p switch
    {
        UsagePeriod.Week => Lang.T("7 gün"),
        UsagePeriod.Month => Lang.T("30 gün"),
        _ => Lang.T("Bugün"),
    };
}
