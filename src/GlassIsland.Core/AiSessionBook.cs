namespace GlassIsland.Core;

/// <summary>Yapay zekâ sayfasındaki oturum satırı.</summary>
/// <param name="Message">Biten oturumun son mesajı. Yalnızca bellekte durur; hiçbir yere yazılmaz.</param>
/// <param name="CanFocus">Oturumun penceresi biliniyor, öne getirilebilir.</param>
public sealed record AiSession(string Source, string Id, string? Folder, AiState State, DateTime UpdatedAt,
    string? Message = null, bool CanFocus = false);

/// <summary>Açık ve yeni biten oturumlar. İzleyicilerin iş parçacıklarından yazılır, arayüzden okunur.</summary>
public sealed class AiSessionBook
{
    /// <summary>Biten oturum listede bu kadar kalır.</summary>
    public static readonly TimeSpan KeepFinished = TimeSpan.FromHours(1);
    public const int MaxMessage = 20_000;

    readonly object _gate = new();
    readonly Dictionary<(string Source, string Id), AiSession> _sessions = new();

    /// <summary>Kaynağın şu an görülen oturumları. Artık görülmeyen, çalışıyor ya da bekliyor sanılan oturum bitmiş sayılır.</summary>
    public void Update(string source, IEnumerable<AiSession> seen, DateTime now)
    {
        lock (_gate)
        {
            var open = _sessions.Values.Where(s => s.Source == source && s.State is (AiState.Running or AiState.Waiting)).ToList();
            foreach (var old in open) _sessions[(source, old.Id)] = old with { State = AiState.Done };
            foreach (var session in seen)
            {
                bool finished = session.State is AiState.Done or AiState.Error;
                _sessions[(source, session.Id)] = session with { Message = finished ? Trim(session.Message) : null };
            }
            foreach (var old in _sessions.Values.Where(s => s.State is (AiState.Done or AiState.Error) && now - s.UpdatedAt > KeepFinished).ToList())
                _sessions.Remove((old.Source, old.Id));
        }
    }

    public void Clear() { lock (_gate) _sessions.Clear(); }

    static string? Trim(string? message) => string.IsNullOrWhiteSpace(message) ? null
        : message.Length > MaxMessage ? message[..MaxMessage] + "…" : message.Trim();

    /// <summary>Seni bekleyenler, çalışanlar, yeni bitenler; her grupta en yeni önce.</summary>
    public IReadOnlyList<AiSession> List()
    {
        static int Rank(AiState s) => s switch { AiState.Waiting => 0, AiState.Running => 1, _ => 2 };
        lock (_gate) return _sessions.Values.OrderBy(s => Rank(s.State)).ThenByDescending(s => s.UpdatedAt).ThenBy(s => s.Id, StringComparer.Ordinal).ToList();
    }
}
