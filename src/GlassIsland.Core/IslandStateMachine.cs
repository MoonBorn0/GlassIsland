namespace GlassIsland.Core;

public record MediaInfo(string Title, string Artist, bool IsPlaying, bool IsPlayerVideo = false, bool IsChrome = false);
public sealed record VideoInfo(string Title, double Aspect);

public enum LevelKind { Volume, Brightness, Seek }

public enum IslandViewKind { Idle, Media, Ai, Battery, Level, LimitAlert, Permission, Timer, Reminder, Device, Notice, Update, Download, Video }

/// <summary>Ana görünümün yanında küçük baloncukta gösterilen ikinci etkinlik (müzik ya da başka bir yapay zeka).</summary>
public record IslandSecondary(MediaInfo? Media = null, AiStatus? Ai = null);

public record IslandView(
    IslandViewKind Kind,
    MediaInfo? Media = null,
    AiStatus? Ai = null,
    LevelKind Level = default,
    double Value = 0,
    bool Charging = false,
    IslandSecondary? Secondary = null,
    IReadOnlyList<SourceLimits>? Limits = null,
    IReadOnlyList<SourceUsage>? Usage = null,
    SystemStats? System = null,
    bool Tucked = false,
    LimitAlert? LimitAlert = null,
    PermissionTicket? Permission = null,
    string? TimerAlert = null,
    string? TimerText = null,
    CaptureUse? Capture = null,
    ConnectedDevice? Device = null,
    AppUpdate? Update = null,
    string? Reminder = null,
    AppNotice? Notice = null,
    DownloadInfo? Download = null,
    DownloadInfo? DownloadCard = null,
    VideoInfo? Video = null,
    bool Lyrics = false,
    AiSession? Work = null,
    AiMark Mark = AiMark.None,
    string? LevelText = null,
    Countdown? Countdown = null);

/// <summary>Adada o an neyin görüneceğine karar verir. Öncelik: Permission > Level > Battery > Timer > Reminder > Device > Notice > LimitAlert > Update > Download > Video > Ai > Media > Idle.</summary>
public sealed class IslandStateMachine
{
    public static readonly TimeSpan LevelDuration = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan BatteryDuration = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan ReminderDuration = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan NoticeDuration = TimeSpan.FromSeconds(6);
    public static readonly TimeSpan NoticeReleaseDuration = TimeSpan.FromSeconds(2);
    public const int MaxNotices = 5;
    public static readonly TimeSpan DeviceDuration = TimeSpan.FromSeconds(4);
    public static readonly TimeSpan UpdateDuration = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan AiFinishedDuration = TimeSpan.FromSeconds(5);
    /// <summary>Güncelleme gelmeyen "çalışıyor" durumu bu süreden sonra düşer (gönderen kapanmış olabilir).</summary>
    public static readonly TimeSpan AiRunningTimeout = TimeSpan.FromMinutes(10);

    /// <summary>Claude ve Codex'in adada yanıt bekleyen izin istekleri.</summary>
    public PermissionQueue Permissions { get; } = new();

    /// <summary>Claude ve Codex oturumları; yapay zekâ sayfasındaki liste.</summary>
    public AiSessionBook Sessions { get; } = new();

    /// <summary>Zamanlayıcı, pomodoro ve kronometre.</summary>
    public IslandTimer Timer { get; } = new();

    CaptureUse _capture = CaptureUse.None;
    public void SetCapture(CaptureUse capture) => _capture = capture;

    VideoInfo? _video;
    public void SetVideo(VideoInfo? video) => _video = video;

    MediaInfo? _media;
    /// <summary>Son bilinen parça (ada başka bir şey gösterirken müzik sayfası için).</summary>
    public MediaInfo? Media => _media;
    DateTime _mediaShowUntil, _aiShowUntil;

    /// <summary>Yeni bir olay (müzik başladı, şarkı değişti, AI durumu değişti) bu kadar görünür, sonra ada içeri çekilir.</summary>
    public static readonly TimeSpan PeekDuration = TimeSpan.FromSeconds(5);
    readonly Dictionary<string, AiStatus> _ai = new(StringComparer.OrdinalIgnoreCase);
    (LevelKind Kind, double Value, DateTime Until, string? Text)? _level;
    (int Percent, bool Charging, DateTime Until)? _battery;
    (ConnectedDevice Device, DateTime Until)? _device;
    (AppUpdate Update, DateTime Until)? _update;
    readonly Dictionary<string, SourceLimits> _limits = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, SourceUsage> _usage = new(StringComparer.OrdinalIgnoreCase);
    readonly Queue<SourceLimits> _pendingLimits = new();
    readonly LimitAlerts _limitAlerts = new();
    readonly LimitForecaster _forecaster = new();
    Countdown? _countdown;
    SystemStats? _system;
    bool _doNotDisturb, _mediaInFront;

    /// <summary>Kullanıcı müzik baloncuğuna tıkladı: yapay zeka çalışırken de müzik ana görünüme geçer,
    /// yapay zeka baloncuğa iner. Onay bekleyen yapay zeka yine öne çıkar.</summary>
    public void BringMediaToFront(DateTime now)
    {
        if (_media == null) return;
        _mediaInFront = true;
        _mediaShowUntil = now + PeekDuration;
    }

    /// <summary>Yapay zeka baloncuğuna tıklandı: yapay zeka yeniden ana görünüme döner.</summary>
    public void BringAiToFront(DateTime now)
    {
        _mediaInFront = false;
        _aiShowUntil = now + PeekDuration;
    }

    /// <summary>Rahatsız etme modu: yeni müzik/AI/limit olayları adayı kendiliğinden açmaz; ses/parlaklık/pil/zamanlayıcı çalışır.</summary>
    public bool DoNotDisturb
    {
        get => _doNotDisturb;
        set
        {
            _doNotDisturb = value;
            if (!value) return;
            _limitAlerts.Clear();
            _notices.Clear();
            _noticeUntil = null;
            _noticeHeld = false;
        }
    }

    bool _showAi = true;

    /// <summary>Kapalıyken yapay zekâ adada hiç görünmez, izin isteği de alınmaz; durumlar yalnızca dock rozetleri için tutulur.</summary>
    public bool ShowAi
    {
        get => _showAi;
        set
        {
            _showAi = value;
            if (value) return;
            Permissions.DismissAll();
            _limits.Clear();
            _forecaster.Clear();
            _usage.Clear();
            _pendingLimits.Clear();
            _limitAlerts.Clear();
        }
    }

    /// <summary>Yapay zekâ izleyicileri durdu: son durumlar ekranda kalmasın.</summary>
    public void ClearAi()
    {
        _ai.Clear();
        Sessions.Clear();
    }

    public void SetMedia(MediaInfo? media, DateTime? now = null)
    {
        if (!_doNotDisturb && media != null && (_media == null || _media.Title != media.Title || (!_media.IsPlaying && media.IsPlaying)))
            _mediaShowUntil = (now ?? DateTime.UtcNow) + PeekDuration;
        _media = media;
    }
    /// <summary>Her kaynak (Claude, Codex, ...) kendi durumunu tutar; biri diğerini ezmez.</summary>
    public void SetAi(AiStatus status, DateTime? now = null)
    {
        if (!_doNotDisturb && (!_ai.TryGetValue(status.Source, out var old) || old.State != status.State))
            _aiShowUntil = (now ?? DateTime.UtcNow) + PeekDuration;
        _ai[status.Source] = status;
    }

    /// <summary>Kaynağın son bilinen abonelik limitleri (her görünüme eklenir; süresi geçen pencereler düşer).</summary>
    public void SetLimits(SourceLimits limits)
    {
        if (!_showAi) return;
        _limits[limits.Source] = limits;
        _forecaster.Add(limits);
        _pendingLimits.Enqueue(limits);
    }

    /// <summary>Kaynağın abonelik limitlerini verilen anla hemen değerlendirir.</summary>
    public void SetLimits(SourceLimits limits, DateTime now)
    {
        _limits[limits.Source] = limits;
        _forecaster.Add(limits);
        DrainPendingLimits(now);
        _limitAlerts.Update(limits, now, suppress: _doNotDisturb);
    }

    /// <summary>Ekrandaki limit uyarısını kapatır (ör. kullanıcı adaya tıkladığında).</summary>
    public void DismissLimitAlert(DateTime? now = null) => _limitAlerts.Dismiss(now ?? DateTime.UtcNow);

    /// <summary>Kaynağın dönem kullanım özeti (bugün / 7 gün / 30 gün).</summary>
    public void SetUsage(SourceUsage usage)
    {
        if (_showAi) _usage[usage.Source] = usage;
    }

    public void SetSystemStats(SystemStats stats) => _system = stats;

    public void ShowLevel(LevelKind kind, double value, DateTime now, string? text = null) =>
        _level = (kind, Math.Clamp(value, 0, 1), now + LevelDuration, text);

    public void ShowBattery(int percent, bool charging, DateTime now) =>
        _battery = (Math.Clamp(percent, 0, 100), charging, now + BatteryDuration);

    /// <summary>Bir Bluetooth aygıtı bağlandı.</summary>
    public void ShowDevice(ConnectedDevice device, DateTime now)
    {
        if (!_doNotDisturb || device.Low) _device = (device, now + (device.Low ? TimeSpan.FromSeconds(6) : DeviceDuration));
    }

    public void SetCountdown(Countdown? countdown) => _countdown = countdown;
    public LimitForecast? Forecast(string source, DateTime now) => _forecaster.For(source, now);

    /// <summary>Yeni sürüm kartı. Rahatsız Etmeyin açıksa gösterilmez ve false döner; sonraki denetimde yeniden denenir.</summary>
    public bool ShowUpdate(AppUpdate update, DateTime now)
    {
        if (_doNotDisturb) return false;
        _update = (update, now + UpdateDuration);
        return true;
    }

    readonly Queue<string> _reminders = new();
    DateTime? _reminderUntil;

    /// <summary>Saati gelen not. Aynı anda gelenler sırayla görünür.</summary>
    public void Remind(string text) => _reminders.Enqueue(text);

    /// <summary>Ekrandaki hatırlatmayı kapatır (kullanıcı tıkladı).</summary>
    public void DismissReminder()
    {
        if (_reminderUntil == null) return;
        _reminders.Dequeue();
        _reminderUntil = null;
    }

    DownloadInfo? _download, _downloadCard;
    DateTime _downloadUntil;

    /// <summary>Süren indirme. Yenisi kısa süre kart olarak, sonra boştaki adada boyutuyla görünür.</summary>
    public void SetDownload(DownloadInfo? download, DateTime now)
    {
        if (download != null && _download?.Name != download.Name && !_doNotDisturb) (_downloadCard, _downloadUntil) = (download, now + PeekDuration);
        else if (_downloadCard is { Done: false }) _downloadCard = download;
        _download = download;
    }

    public void DownloadFinished(DownloadInfo download, DateTime now)
    {
        if (!_doNotDisturb) (_downloadCard, _downloadUntil) = (download, now + PeekDuration);
    }

    public void DismissDownload() => _downloadCard = null;

    readonly Queue<AppNotice> _notices = new();
    DateTime? _noticeUntil;
    bool _noticeHeld;

    /// <summary>Başka bir uygulamanın bildirimi. Art arda gelenler sırayla görünür, çok birikirse eskiler düşer.</summary>
    public void ShowNotice(AppNotice notice)
    {
        if (_doNotDisturb) return;
        _notices.Enqueue(notice);
        if (_notices.Count <= MaxNotices) return;
        if (_noticeHeld && _noticeUntil != null)
        {
            // Fare üstündeyken gösterilen bildirimi koru, sıradaki en eskiyi düşür.
            var current = _notices.Dequeue();
            _notices.Dequeue();
            var rest = _notices.ToArray();
            _notices.Clear();
            _notices.Enqueue(current);
            foreach (var item in rest) _notices.Enqueue(item);
            return;
        }
        _notices.Dequeue();
        _noticeUntil = null;
    }

    /// <summary>Fare bildirimin üstündeyken süreyi durdurur; ayrılınca kısa süre daha kalır.</summary>
    public void HoldNotice(bool hovered, DateTime now)
    {
        if (hovered == _noticeHeld) return;
        _noticeHeld = hovered;
        if (!hovered && _noticeUntil != null) _noticeUntil = now + NoticeReleaseDuration;
    }

    public void DismissNotice()
    {
        _noticeHeld = false;
        if (_noticeUntil == null) return;
        _notices.Dequeue();
        _noticeUntil = null;
    }

    public void DismissUpdate() => _update = null;

    /// <summary>Şu an canlı olan tüm yapay zeka durumları (dock rozetleri için), öncelik sırasıyla.</summary>
    public IReadOnlyList<AiStatus> AiStatuses(DateTime now) => ActiveAi(now);

    public IslandView Current(DateTime now)
    {
        DrainPendingLimits(now);
        Timer.Update(now);
        var alert = _limitAlerts.Current(now, suppress: _doNotDisturb);
        var limits = _limits.Values.Select(l => l.Live(now)).OfType<SourceLimits>()
                                   .OrderBy(l => l.Source, StringComparer.OrdinalIgnoreCase).ToList();
        var usage = _usage.Values.OrderBy(u => u.Source, StringComparer.OrdinalIgnoreCase).ToList();
        var timerText = Timer.Display(now);
        var work = _showAi ? Sessions.Working() : null;
        // Adımlar ve biten iş noktası sessizdir, adayı açmaz: Rahatsız Etmeyin açıkken de görünür.
        var view = Pick(now, alert) with
        {
            Limits = limits, Usage = usage, System = _system, TimerText = timerText,
            Capture = _capture.Any ? _capture : null, Download = _download,
            Work = work,
            Countdown = _countdown is { Soon: true } || timerText == null && _download == null && work == null
                ? _countdown : null,
            Mark = _showAi ? Sessions.Mark(now) : AiMark.None,
        };
        return view with { Tucked = ShouldTuck(view, now) };
    }

    void DrainPendingLimits(DateTime now)
    {
        while (_pendingLimits.Count > 0)
            _limitAlerts.Update(_pendingLimits.Dequeue(), now, suppress: _doNotDisturb);
    }

    /// <summary>
    /// Müzik ve çalışan AI, ilk 5 saniyeden sonra içeri çekilir (fareyle üstüne gelince açılır).
    /// Onay bekleyen AI, biten/hatalı AI, ses ve pil hiç çekilmez; Rahatsız Etme açıkken yalnızca ses/parlaklık/pil/zamanlayıcı açılır.
    /// </summary>
    bool ShouldTuck(IslandView v, DateTime now)
    {
        if (_doNotDisturb)
            return v.Kind is IslandViewKind.Media or IslandViewKind.Ai or IslandViewKind.LimitAlert;
        return v.Kind switch
        {
            IslandViewKind.Media => now >= _mediaShowUntil,
            IslandViewKind.Ai => v.Ai?.State == AiState.Running && now >= _aiShowUntil
                                 && v.Secondary?.Ai?.State != AiState.Waiting,
            _ => false,
        };
    }

    IslandView Pick(DateTime now, LimitAlert? alert)
    {
        if (Permissions.Current is { } permission)
            return new IslandView(IslandViewKind.Permission, Permission: permission);
        if (_level is { } l && now < l.Until)
            return new IslandView(IslandViewKind.Level, Level: l.Kind, Value: l.Value, LevelText: l.Text);
        if (_battery is { } b && now < b.Until)
            return new IslandView(IslandViewKind.Battery, Value: b.Percent, Charging: b.Charging);
        if (Timer.Alert(now) is { } timer) // kullanıcının kendi kurduğu süre: Rahatsız Etmeyin'de de çıkar
            return new IslandView(IslandViewKind.Timer, TimerAlert: timer);
        if (now >= _reminderUntil) DismissReminder();
        if (_reminders.TryPeek(out var reminder)) // bunu da kullanıcı kurdu
        {
            _reminderUntil ??= now + ReminderDuration;
            return new IslandView(IslandViewKind.Reminder, Reminder: reminder);
        }
        if (_device is { } d && now < d.Until && (!_doNotDisturb || d.Device.Low))
            return new IslandView(IslandViewKind.Device, Device: d.Device);
        if (!_noticeHeld && now >= _noticeUntil) DismissNotice();
        if (_notices.TryPeek(out var notice))
        {
            _noticeUntil ??= now + NoticeDuration;
            return new IslandView(IslandViewKind.Notice, Notice: notice);
        }
        if (!_doNotDisturb && alert != null)
            return new IslandView(IslandViewKind.LimitAlert, LimitAlert: alert);
        if (!_doNotDisturb && _update is { } u && now < u.Until)
            return new IslandView(IslandViewKind.Update, Update: u.Update);
        if (!_doNotDisturb && _downloadCard is { } card && now < _downloadUntil)
            return new IslandView(IslandViewKind.Download, DownloadCard: card);
        var ais = _showAi ? ActiveAi(now) : [];
        if (_video is { } video)
            return new IslandView(IslandViewKind.Video, Ai: ais.FirstOrDefault(a => a.State == AiState.Waiting), Video: video);
        if (ais.Count == 0 || _media == null) _mediaInFront = false;
        if (_mediaInFront && _media is { } front && ais[0].State != AiState.Waiting)
            return new IslandView(IslandViewKind.Media, Media: front, Secondary: new IslandSecondary(Ai: ais[0]));
        if (ais.Count > 0)
            return new IslandView(IslandViewKind.Ai, Ai: ais[0], Secondary: PickSecondary(ais));
        if (_media is { } m)
            return new IslandView(IslandViewKind.Media, Media: m);
        return new IslandView(IslandViewKind.Idle);
    }

    /// <summary>Gösterilebilecek yapay zeka durumları, öncelik sırasıyla:
    /// onay bekleyen > çalışan > son 5 sn içinde biten/hata veren; her grupta en yeni önce.</summary>
    List<AiStatus> ActiveAi(DateTime now)
    {
        bool Live(AiStatus a) => a.State is AiState.Running or AiState.Waiting
            ? now < a.UpdatedAt + AiRunningTimeout
            : now < a.UpdatedAt + AiFinishedDuration;
        static int Rank(AiState s) => s switch { AiState.Waiting => 0, AiState.Running => 1, _ => 2 };
        return _ai.Values.Where(Live).OrderBy(a => Rank(a.State)).ThenByDescending(a => a.UpdatedAt).ToList();
    }

    /// <summary>Baloncuk: başka bir kaynak hâlâ çalışıyor/bekliyorsa o; yoksa çalan müzik.</summary>
    IslandSecondary? PickSecondary(List<AiStatus> ais)
    {
        var other = ais.Skip(1).FirstOrDefault(a => a.State is AiState.Running or AiState.Waiting);
        if (other != null) return new IslandSecondary(Ai: other);
        if (_media is { IsPlaying: true } m) return new IslandSecondary(Media: m);
        return null;
    }
}
