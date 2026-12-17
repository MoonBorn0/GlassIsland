namespace GlassIsland.Core;

/// <summary>Kenar çubuğundaki bir kaynak: halka ve "Token maliyetleri" tablosu satırı.</summary>
/// <param name="Limit">Canlı limit (yoksa null: halkada token gösterilir).</param>
/// <param name="Tokens">Seçili dönemdeki token.</param>
/// <param name="CostUsd">Seçili dönemdeki tahmini API maliyeti (yalnız fiyatı bilinen kaynaklar).</param>
public record CostRow(string Source, SourceLimits? Limit, long Tokens, decimal? CostUsd)
{
    public double? RemainingPercent => Limit?.Primary?.RemainingPercent;
}

public record CostTable(IReadOnlyList<CostRow> Rows, long TotalTokens, decimal? TotalCostUsd)
{
    /// <summary>Limitler ve kullanımın birleşimi; kaynak adına göre sıralı. Ne limiti ne de bu dönemde tokeni olan kaynak atlanır.</summary>
    public static CostTable Build(IReadOnlyList<SourceLimits>? limits, IReadOnlyList<SourceUsage>? usage, UsagePeriod period)
    {
        var sources = (limits ?? []).Select(l => l.Source).Concat((usage ?? []).Select(u => u.Source))
                                    .Distinct(StringComparer.OrdinalIgnoreCase)
                                    .OrderBy(s => s, StringComparer.OrdinalIgnoreCase);
        var rows = new List<CostRow>();
        foreach (var s in sources)
        {
            var l = limits?.FirstOrDefault(x => string.Equals(x.Source, s, StringComparison.OrdinalIgnoreCase));
            var p = usage?.FirstOrDefault(x => string.Equals(x.Source, s, StringComparison.OrdinalIgnoreCase))?.For(period);
            if (l?.Primary == null && (p == null || p.Tokens == 0)) continue;
            rows.Add(new CostRow(s, l?.Primary == null ? null : l, p?.Tokens ?? 0, p?.CostUsd));
        }
        var costs = rows.Where(r => r.CostUsd != null).Select(r => r.CostUsd!.Value).ToList();
        return new CostTable(rows, rows.Sum(r => r.Tokens), costs.Count == 0 ? null : costs.Sum());
    }
}
