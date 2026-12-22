namespace GlassIsland.Core;

public enum TimerMode { Off, Countdown, Focus, Break, Stopwatch }

/// <summary>Zamanlayıcı, pomodoro ve kronometre; aynı anda biri çalışır. Yalnızca arayüz iş parçacığından kullanılır.</summary>
public sealed class IslandTimer
{
    public static readonly TimeSpan FocusLength = TimeSpan.FromMinutes(25), BreakLength = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan AlertDuration = TimeSpan.FromSeconds(10);

    TimeSpan _length, _elapsed;
    DateTime? _runningSince;
    (Func<string> Text, DateTime Until)? _alert;

    public TimerMode Mode { get; private set; }
    public bool Paused => Mode != TimerMode.Off && _runningSince == null;
    /// <summary>Pomodoroda kaçıncı odaklanma turu.</summary>
    public int Round { get; private set; }

    /// <summary>Süre doldu (Rahatsız Etmeyin'de de uyarı çıkar ve ses çalar).</summary>
    public event Action<string>? Finished;

    public void StartCountdown(TimeSpan length, DateTime now) => Begin(TimerMode.Countdown, length, now);
    public void StartStopwatch(DateTime now) => Begin(TimerMode.Stopwatch, TimeSpan.Zero, now);

    public void StartPomodoro(DateTime now)
    {
        Round = 1;
        Begin(TimerMode.Focus, FocusLength, now);
    }

    void Begin(TimerMode mode, TimeSpan length, DateTime now)
    {
        (Mode, _length, _elapsed, _runningSince, _alert) = (mode, length, TimeSpan.Zero, now, null);
    }

    public void TogglePause(DateTime now)
    {
        if (Mode == TimerMode.Off) return;
        if (_runningSince == null) { _runningSince = now; return; }
        _elapsed = Elapsed(now);
        _runningSince = null;
    }

    public void Extend(TimeSpan by)
    {
        if (Mode is not (TimerMode.Off or TimerMode.Stopwatch)) _length += by;
    }

    public void Stop() => (Mode, _runningSince, _alert) = (TimerMode.Off, null, null);

    // Bilgisayarın saati geri alınırsa süre eksiye düşmesin.
    TimeSpan Elapsed(DateTime now) =>
        _runningSince is { } since && now > since ? _elapsed + (now - since) : _elapsed;

    /// <summary>Süresi dolanı bitirir; pomodoroda sıradaki bölümü başlatır.</summary>
    public void Update(DateTime now)
    {
        if (Mode is TimerMode.Off or TimerMode.Stopwatch || Elapsed(now) < _length) return;
        Func<string> text;
        switch (Mode)
        {
            case TimerMode.Focus:
                Begin(TimerMode.Break, BreakLength, now);
                text = () => Lang.F("{0}. tur bitti · 5 dk mola", Round);
                break;
            case TimerMode.Break:
                Round++;
                Begin(TimerMode.Focus, FocusLength, now);
                text = () => Lang.F("Mola bitti · {0}. tur başladı", Round);
                break;
            default:
                text = () => Lang.F("Süre doldu · {0}", Format(_length));
                Stop();
                break;
        }
        _alert = (text, now + AlertDuration);
        Finished?.Invoke(text());
    }

    public string? Alert(DateTime now) => _alert is { } a && now < a.Until ? a.Text() : null;

    /// <summary>Kalan (kronometrede geçen) süre; kapalıysa null. Geri sayım yukarı yuvarlanır: 0:00 görününce bitmiştir.</summary>
    public string? Display(DateTime now)
    {
        if (Mode == TimerMode.Off) return null;
        if (Mode == TimerMode.Stopwatch) return Format(Elapsed(now));
        var left = _length - Elapsed(now);
        return Format(TimeSpan.FromSeconds(Math.Max(0, Math.Ceiling(left.TotalSeconds))));
    }

    public static string Format(TimeSpan t) => t.TotalHours >= 1
        ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}"
        : $"{t.Minutes}:{t.Seconds:00}";
}
