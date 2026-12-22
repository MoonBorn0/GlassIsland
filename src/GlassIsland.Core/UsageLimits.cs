namespace GlassIsland.Core;

/// <summary>Bir kullanım limiti penceresi (ör. 5 saatlik ya da haftalık): yüzde kaçı kullanıldı, ne zaman sıfırlanır.</summary>
public record LimitWindow(double UsedPercent, DateTime ResetsAtUtc)
{
    /// <summary>Kalan yüzde (0-100).</summary>
    public double RemainingPercent => Math.Clamp(100 - UsedPercent, 0, 100);
}

/// <summary>Bir aracın (Claude, Codex) abonelik limitleri. Bilinmeyen pencere null.</summary>
public record SourceLimits(string Source, LimitWindow? FiveHour, LimitWindow? Week, DateTime UpdatedAt)
{
    /// <summary>Sıfırlanma zamanı geçmiş pencereleri atar; hiçbiri kalmazsa null.</summary>
    public SourceLimits? Live(DateTime now)
    {
        var five = FiveHour is { } f && now < f.ResetsAtUtc ? f : null;
        var week = Week is { } w && now < w.ResetsAtUtc ? w : null;
        return five == null && week == null ? null : this with { FiveHour = five, Week = week };
    }

    /// <summary>Halkada gösterilecek pencere: önce 5 saatlik, yoksa haftalık.</summary>
    public LimitWindow? Primary => FiveHour ?? Week;
}

public static class LimitFormatter
{
    /// <summary>"%49" biçimi (0-100 arası yuvarlanır, 100'ü aşabilir).</summary>
    public static string Percent(double used) => Lang.Percent(Math.Max(0, used));

    /// <summary>Kalan süre: "3 sa 12 dk", "45 dk", "2 gün 4 sa", "1 dk'dan az".</summary>
    public static string Remaining(DateTime resetsAtUtc, DateTime now)
    {
        var left = resetsAtUtc - now;
        if (left.TotalMinutes < 1) return Lang.T("1 dk'dan az");
        if (left.TotalHours < 1) return Lang.F("{0} dk", (int)left.TotalMinutes);
        if (left.TotalDays < 1) return left.Minutes == 0
            ? Lang.F("{0} sa", (int)left.TotalHours)
            : Lang.F("{0} sa {1} dk", (int)left.TotalHours, left.Minutes);
        return left.Hours == 0 ? Lang.F("{0} gün", (int)left.TotalDays) : Lang.F("{0} gün {1} sa", (int)left.TotalDays, left.Hours);
    }

    /// <summary>Tek satır özet: "5 sa %49 (3 sa 12 dk) · Hafta %12".</summary>
    public static string Summary(SourceLimits l, DateTime now)
    {
        var parts = new List<string>();
        if (l.FiveHour is { } f) parts.Add(Lang.F("5 sa {0} ({1})", Percent(f.UsedPercent), Remaining(f.ResetsAtUtc, now)));
        if (l.Week is { } w) parts.Add(Lang.F("Hafta {0}", Percent(w.UsedPercent)));
        return string.Join(" · ", parts);
    }
}
