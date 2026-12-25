namespace GlassIsland.Core;

/// <summary>Yapay zekâ sayfasındaki oturum satırı.</summary>
/// <param name="Message">Biten oturumun son mesajı. Yalnızca bellekte durur; hiçbir yere yazılmaz.</param>
/// <param name="CanFocus">Oturumun penceresi biliniyor, öne getirilebilir.</param>
public sealed record AiSession(string Source, string Id, string? Folder, AiState State, DateTime UpdatedAt,
    string? Message = null, bool CanFocus = false, AiProgress? Progress = null);

/// <summary>Açık ve yeni biten oturumlar. İzleyicilerin iş parçacıklarından yazılır, arayüzden okunur.</summary>
public sealed class AiSessionBook
{
    /// <summary>Biten oturum listede bu kadar kalır.</summary>
    public static readonly TimeSpan KeepFinished = TimeSpan.FromHours(1);
    /// <summary>Bakılan işin yeşil noktası bu kadar görünür.</summary>
    public static readonly TimeSpan SeenDuration = TimeSpan.FromSeconds(3);
    public const int MaxMessage = 20_000;

    readonly object _gate = new();
    readonly Dictionary<(string Source, string Id), AiSession> _sessions = new();
    readonly HashSet<(string Source, string Id)> _unseen = new();
    readonly HashSet<(string Source, string Id)> _awaitingMessage = new();
    DateTime? _seenAt;

    /// <summary>Kaynağın şu an görülen oturumları. Artık görülmeyen, çalışıyor ya da bekliyor sanılan oturum bitmiş sayılır.</summary>
    public void Update(string source, IEnumerable<AiSession> seen, DateTime now)
    {
        lock (_gate)
        {
            var open = _sessions.Values.Where(s => s.Source == source && s.State is (AiState.Running or AiState.Waiting)).ToList();
            foreach (var old in open)
            {
                var key = (source, old.Id);
                _sessions[key] = old with { State = AiState.Done };
                _awaitingMessage.Add(key);
            }
            foreach (var session in seen)
            {
                var key = (source, session.Id);
                bool finished = session.State is AiState.Done or AiState.Error;
                var next = session with { Message = finished ? Trim(session.Message) : null };
                _sessions[key] = next;
                if (!finished)
                {
                    _unseen.Remove(key);
                    _awaitingMessage.Remove(key);
                }
                else if (_awaitingMessage.Contains(key) && (next.State == AiState.Error || next.Message != null))
                {
                    _awaitingMessage.Remove(key);
                    _unseen.Add(key);
                }
            }
            foreach (var old in _sessions.Values.Where(s => s.State is (AiState.Done or AiState.Error) && now - s.UpdatedAt > KeepFinished).ToList())
            {
                var key = (old.Source, old.Id);
                _sessions.Remove(key);
                _unseen.Remove(key);
                _awaitingMessage.Remove(key);
            }
        }
    }

    /// <summary>Bakılmamış biten işleri görüldü sayar; yoksa bir şey yapmaz.</summary>
    public void MarkSeen(DateTime now)
    {
        lock (_gate)
        {
            if (_unseen.Count == 0) return;
            _unseen.Clear();
            _seenAt = now;
        }
    }

    /// <summary>Kapalı adadaki biten iş işareti: bakılmamış varsa Unseen, yeni bakıldıysa Seen, yoksa None.</summary>
    public AiMark Mark(DateTime now)
    {
        lock (_gate)
        {
            if (_unseen.Count > 0) return AiMark.Unseen;
            return _seenAt is { } at && now < at + SeenDuration ? AiMark.Seen : AiMark.None;
        }
    }

    /// <summary>Kapalı adada gösterilecek çalışan oturum: adım listesi olan önce (Claude'un iş verdiği Codex onu örtmesin), sonra başlangıcı en yeni olan (başlangıcı bilinmeyenler sonda, eşitlikte Id sırası).</summary>
    public AiSession? Working()
    {
        lock (_gate)
            return _sessions.Values
                .Where(s => s.State == AiState.Running && s.Progress != null)
                .OrderByDescending(s => s.Progress!.Steps.Count > 0)
                .ThenByDescending(s => s.Progress!.StartedAt)
                .ThenBy(s => s.Id, StringComparer.Ordinal)
                .FirstOrDefault();
    }

    public void Clear()
    {
        lock (_gate)
        {
            _sessions.Clear();
            _unseen.Clear();
            _awaitingMessage.Clear();
            _seenAt = null;
        }
    }

    static string? Trim(string? message) => string.IsNullOrWhiteSpace(message) ? null
        : message.Length > MaxMessage ? message[..MaxMessage] + "…" : message.Trim();

    /// <summary>Seni bekleyenler, çalışanlar, yeni bitenler; her grupta en yeni önce.</summary>
    public IReadOnlyList<AiSession> List()
    {
        static int Rank(AiState s) => s switch { AiState.Waiting => 0, AiState.Running => 1, _ => 2 };
        lock (_gate) return _sessions.Values.OrderBy(s => Rank(s.State)).ThenByDescending(s => s.UpdatedAt).ThenBy(s => s.Id, StringComparer.Ordinal).ToList();
    }
}
