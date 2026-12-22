namespace GlassIsland.Core;

/// <summary>Abonelik limit penceresinin türü.</summary>
public enum LimitWindowKind { FiveHour, Week }

/// <summary>Limit uyarısının türü: düşük kalan kota ya da yenilenmiş pencere.</summary>
public enum LimitAlertKind { Low, Reset }

/// <summary>Adada geçici olarak gösterilecek limit uyarısı.</summary>
public record LimitAlert(
    string Source,
    LimitWindowKind Window,
    LimitAlertKind Kind,
    double RemainingPercent,
    DateTime Until)
{
    /// <summary>Kullanıcıya gösterilecek uyarı metni.</summary>
    public string Message => FormatMessage(Source, Window, Kind, RemainingPercent);

    public static string FormatMessage(string source, LimitWindowKind window, LimitAlertKind kind, double remainingPercent)
    {
        string windowLabel = window == LimitWindowKind.FiveHour ? Lang.T("5 saatlik") : Lang.T("haftalık");
        if (kind == LimitAlertKind.Reset)
            return Lang.F("{0} · {1} limit yenilendi", source, windowLabel);

        int pct = Math.Clamp((int)Math.Round(remainingPercent), 0, 9);
        string percent = Lang.Percent(pct);
        if (!Lang.English) percent += RemainingSuffix(pct);
        return Lang.F("{0} · {1} limitin {2} kaldı", source, windowLabel, percent);
    }

    static string RemainingSuffix(int pct) => pct switch
    {
        0 => "'ı",
        1 or 5 or 8 => "'i",
        2 or 7 => "'si",
        3 or 4 => "'ü",
        6 => "'sı",
        9 => "'u",
        _ => "'i",
    };
}

/// <summary>
/// Kaynakların 5 saatlik ve haftalık limit pencerelerini izleyerek %10 altı düşüş ve yenilenme uyarılarını üretir.
/// Aynı pencere için sıfırlanana (ya da %10 üstüne çıkıp yeniden düşene) kadar tekrar uyarmaz.
/// </summary>
public sealed class LimitAlerts
{
    public const double LowThresholdPercent = 10.0;
    public const double ResetJumpPercent = 30.0;
    public static readonly TimeSpan LowDuration = TimeSpan.FromSeconds(6);
    public static readonly TimeSpan ResetDuration = TimeSpan.FromSeconds(4);

    readonly record struct WindowKey(string Source, LimitWindowKind Window);

    sealed class WindowKeyComparer : IEqualityComparer<WindowKey>
    {
        public static readonly WindowKeyComparer Instance = new();
        public bool Equals(WindowKey x, WindowKey y) =>
            x.Window == y.Window && string.Equals(x.Source, y.Source, StringComparison.OrdinalIgnoreCase);
        public int GetHashCode(WindowKey obj) =>
            HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Source), obj.Window);
    }

    sealed class WindowState
    {
        public string Source { get; set; } = "";
        public double LastRemaining { get; set; }
        public DateTime ResetsAtUtc { get; set; }
        public bool LowNotified { get; set; }
        public bool ResetNotified { get; set; }
    }

    readonly record struct PendingAlert(string Source, LimitWindowKind Window, LimitAlertKind Kind, double RemainingPercent);

    readonly Dictionary<WindowKey, WindowState> _windows = new(WindowKeyComparer.Instance);
    readonly List<PendingAlert> _pending = new();
    LimitAlert? _active;

    /// <summary>Yeni limit verisini işler ve şu an gösterilmesi gereken uyarıyı döndürür.</summary>
    public LimitAlert? Update(SourceLimits limits, DateTime now, bool suppress = false)
    {
        if (limits.FiveHour is { } five)
            ProcessWindow(limits.Source, LimitWindowKind.FiveHour, five, now, suppress);
        if (limits.Week is { } week)
            ProcessWindow(limits.Source, LimitWindowKind.Week, week, now, suppress);
        return Current(now, suppress);
    }

    /// <summary>Sıfırlanma zamanı geçen pencereleri ve süresi dolan uyarıyı değerlendirip aktif uyarıyı döndürür.</summary>
    public LimitAlert? Current(DateTime now, bool suppress = false)
    {
        foreach (var (key, state) in _windows)
        {
            if (now >= state.ResetsAtUtc && !state.ResetNotified)
            {
                state.ResetNotified = true;
                state.LowNotified = false;
                state.LastRemaining = 100.0;
                if (!suppress)
                    Enqueue(state.Source, key.Window, LimitAlertKind.Reset, 100.0, now);
            }
        }

        if (_active != null && now >= _active.Until)
            _active = null;

        if (_active == null && _pending.Count > 0)
            ActivateNext(now);

        return _active;
    }

    /// <summary>Ekrandaki aktif uyarıyı kapatır; sırada başka uyarı varsa ona geçer.</summary>
    public void Dismiss(DateTime now)
    {
        _active = null;
        if (_pending.Count > 0)
            ActivateNext(now);
    }

    /// <summary>Aktif ve bekleyen uyarıları temizler; pencere izleme durumunu korur.</summary>
    public void Clear()
    {
        _active = null;
        _pending.Clear();
    }

    void ProcessWindow(string source, LimitWindowKind window, LimitWindow incoming, DateTime now, bool suppress)
    {
        var key = new WindowKey(source, window);
        double rem = incoming.RemainingPercent;

        if (!_windows.TryGetValue(key, out var state))
        {
            // İlk kez görülen ve zaten süresi geçmiş pencere için uyarı üretme.
            if (now >= incoming.ResetsAtUtc) return;

            state = new WindowState
            {
                Source = source,
                LastRemaining = rem,
                ResetsAtUtc = incoming.ResetsAtUtc,
            };
            _windows[key] = state;

            if (rem < LowThresholdPercent)
            {
                state.LowNotified = true;
                if (!suppress)
                    Enqueue(source, window, LimitAlertKind.Low, rem, now);
            }
            return;
        }

        state.Source = source;

        // Önceki pencerenin sıfırlanma zamanı geçtiyse yenilenme uyarısını bir kez üret.
        if (now >= state.ResetsAtUtc)
        {
            if (!state.ResetNotified)
            {
                state.ResetNotified = true;
                state.LowNotified = false;
                state.LastRemaining = 100.0;
                if (!suppress)
                    Enqueue(source, window, LimitAlertKind.Reset, 100.0, now);
            }

            // Gelen veri de eski/süresi geçmişse yeni pencere olarak alma.
            if (now >= incoming.ResetsAtUtc) return;

            // Yeni pencereye geç.
            state.ResetsAtUtc = incoming.ResetsAtUtc;
            state.LastRemaining = rem;
            state.ResetNotified = false;
            state.LowNotified = false;
            if (rem < LowThresholdPercent)
            {
                state.LowNotified = true;
                if (!suppress)
                    Enqueue(source, window, LimitAlertKind.Low, rem, now);
            }
            return;
        }

        // Süresi geçmiş eski veri sırası bozuk geldiyse yok say.
        if (now >= incoming.ResetsAtUtc) return;

        // Kalan yüzde belirgin şekilde (+30 puan ve üzeri) arttıysa pencere yenilenmiş sayılır.
        if (rem - state.LastRemaining >= ResetJumpPercent)
        {
            state.ResetsAtUtc = incoming.ResetsAtUtc;
            state.LastRemaining = rem;
            state.LowNotified = false;
            state.ResetNotified = false;
            if (!suppress)
                Enqueue(source, window, LimitAlertKind.Reset, rem, now);
            return;
        }

        state.ResetsAtUtc = incoming.ResetsAtUtc;
        state.LastRemaining = rem;

        if (rem < LowThresholdPercent)
        {
            if (!state.LowNotified)
            {
                state.LowNotified = true;
                if (!suppress)
                    Enqueue(source, window, LimitAlertKind.Low, rem, now);
            }
        }
        else
        {
            // %10 ve üstüne çıkınca yeniden düşüşte tekrar uyarılabilsin.
            state.LowNotified = false;
        }
    }

    void Enqueue(string source, LimitWindowKind window, LimitAlertKind kind, double remainingPercent, DateTime now)
    {
        for (int i = _pending.Count - 1; i >= 0; i--)
        {
            if (_pending[i].Window == window &&
                string.Equals(_pending[i].Source, source, StringComparison.OrdinalIgnoreCase))
            {
                _pending.RemoveAt(i);
            }
        }

        if (_active != null && _active.Window == window &&
            string.Equals(_active.Source, source, StringComparison.OrdinalIgnoreCase))
        {
            _active = null;
        }

        _pending.Add(new PendingAlert(source, window, kind, remainingPercent));
        if (_active == null)
            ActivateNext(now);
    }

    void ActivateNext(DateTime now)
    {
        var next = _pending[0];
        _pending.RemoveAt(0);
        var duration = next.Kind == LimitAlertKind.Low ? LowDuration : ResetDuration;
        _active = new LimitAlert(next.Source, next.Window, next.Kind, next.RemainingPercent, now + duration);
    }
}
