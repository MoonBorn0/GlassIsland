namespace GlassIsland.Core;

/// <summary>Yanıt bekleyen tek bir istek. Kanca bağlantısı <see cref="Answered"/> bitene kadar açık tutulur.</summary>
public sealed class PermissionTicket(PermissionRequest request, DateTime addedAt)
{
    readonly TaskCompletionSource<PermissionAnswer> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public PermissionRequest Request { get; } = request;
    public DateTime AddedAt { get; } = addedAt;
    public Task<PermissionAnswer> Answered => _answer.Task;
    /// <summary>Soru kartında her soru için seçilenler; yalnızca kullanıcı gönderince dolar.</summary>
    public IReadOnlyList<IReadOnlyCollection<int>>? Choices { get; internal set; }
    internal void Complete(PermissionAnswer answer) => _answer.TrySetResult(answer);
}

/// <summary>İzin istekleri sırası; adada en eskisi görünür. Sunucu, kanca ve arayüz iş parçacıklarından çağrılır.</summary>
public sealed class PermissionQueue
{
    /// <summary>Adada bu süre yanıt verilmezse istek aracın kendi sorusuna bırakılır.</summary>
    public static readonly TimeSpan AnswerWindow = TimeSpan.FromSeconds(90);
    /// <summary>Kart farenin altında belirebilir; yeni kart bu süre dolmadan tıklama kabul etmez.</summary>
    public static readonly TimeSpan ClickGuard = TimeSpan.FromMilliseconds(600);

    readonly object _gate = new();
    readonly List<PermissionTicket> _pending = new();
    PermissionTicket? _shown;
    DateTime _shownAt;

    /// <summary>Sıra değişti (herhangi bir iş parçacığından gelebilir).</summary>
    public event Action? Changed;

    public PermissionTicket? Current { get { lock (_gate) return _pending.FirstOrDefault(); } }
    public int Count { get { lock (_gate) return _pending.Count; } }

    public PermissionTicket Add(PermissionRequest request, DateTime now)
    {
        var ticket = new PermissionTicket(request, now);
        lock (_gate) _pending.Add(ticket);
        Changed?.Invoke();
        return ticket;
    }

    /// <summary>Arayüz kartı ekrana koydu; tıklama koruması buradan başlar.</summary>
    public void MarkShown(PermissionTicket ticket, DateTime now)
    {
        lock (_gate)
        {
            if (_shown == ticket) return;
            _shown = ticket;
            _shownAt = now;
        }
    }

    public bool CanAnswer(PermissionTicket ticket, DateTime now)
    {
        lock (_gate) return _shown == ticket && _pending.FirstOrDefault() == ticket && now - _shownAt >= ClickGuard;
    }

    /// <summary>Kullanıcının düğmeyle verdiği karar. Kart yeni belirdiyse ya da artık önde değilse yok sayılır.</summary>
    public bool Answer(PermissionTicket ticket, PermissionAnswer answer, DateTime now)
    {
        if (ticket.Request.Questions != null) return false; // sorunun yanıtı izin değil, seçimdir
        return Complete(ticket, answer, now);
    }

    /// <summary>Kullanıcının sorulara verdiği yanıtlar. Yanıtsız soru varsa gönderilmez.</summary>
    public bool Answer(PermissionTicket ticket, IReadOnlyList<IReadOnlyCollection<int>> choices, DateTime now)
    {
        if (ticket.Request.Questions is not { } questions || choices.Count != questions.Count
            || !questions.Zip(choices).All(p => p.First.Accepts(p.Second))) return false;
        return Complete(ticket, PermissionAnswer.Allow, now, choices);
    }

    bool Complete(PermissionTicket ticket, PermissionAnswer answer, DateTime now, IReadOnlyList<IReadOnlyCollection<int>>? choices = null)
    {
        lock (_gate)
        {
            if (!CanAnswer(ticket, now)) return false;
            ticket.Choices = choices;
            _pending.Remove(ticket);
        }
        ticket.Complete(answer);
        Changed?.Invoke();
        return true;
    }

    /// <summary>Kararı araca bırakır (süre doldu ya da terminalde yanıtlandı).</summary>
    public void Dismiss(PermissionTicket ticket) => DismissWhere(t => t == ticket);

    public void DismissAll() => DismissWhere(_ => true);

    /// <summary>
    /// Terminalde verilen yanıt ayrıca bildirilmez; oturumun sonraki kancalarından anlaşılır.
    /// PreToolUse kullanılmaz: Claude aynı anda birkaç araç çağırınca bekleyen isteği yanlışlıkla kapatırdı.
    /// </summary>
    public void Observe(ClaudeHook hook)
    {
        DismissWhere(t => t.Request.Source == "Claude" && t.Request.SessionId == hook.SessionId && hook.Event switch
        {
            "SessionEnd" => true,
            "Stop" or "UserPromptSubmit" or "SubagentStop" => t.Request.AgentId == hook.AgentId,
            "PostToolUse" => t.Request.AgentId == hook.AgentId && t.Request.Tool == hook.Tool
                && (t.Request.Questions != null || t.Request.Input == hook.Input), // yanıtlanan sorunun girdisine yanıtlar eklenir
            _ => false,
        });
    }

    /// <summary>Terminalde reddedilen istek kanca göndermez ama konuşma kaydına yazılır. Alt ajanların kaydı ayrıdır.</summary>
    public void Refresh(Func<string, string?, DateTime?> lastWrite) =>
        DismissWhere(t => t.Request.Source == "Claude" && t.Request.AgentId == null &&
                          lastWrite(t.Request.SessionId, t.Request.TranscriptPath) > t.AddedAt.AddSeconds(3));

    void DismissWhere(Predicate<PermissionTicket> match)
    {
        List<PermissionTicket> gone;
        lock (_gate)
        {
            gone = _pending.FindAll(match);
            if (gone.Count == 0) return;
            _pending.RemoveAll(gone.Contains);
        }
        foreach (var ticket in gone) ticket.Complete(PermissionAnswer.None);
        Changed?.Invoke();
    }
}
