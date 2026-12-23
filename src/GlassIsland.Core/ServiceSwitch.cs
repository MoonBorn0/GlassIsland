namespace GlassIsland.Core;

/// <summary>Yalnızca gerektiğinde çalışan servis. Gerek kalmayınca nesnesi kapatılıp bırakılır, gerekince yenisi kurulur.</summary>
/// <param name="cleared">Servis çalışırken kapatılınca ekranda kalan izini siler; uygulama kapanırken çağrılmaz.</param>
public sealed class ServiceSwitch(Func<bool> wanted, Func<IDisposable> start, Action? cleared = null) : IDisposable
{
    IDisposable? _running;

    public bool Running => _running != null;

    public void Sync()
    {
        if (wanted() == Running) return;
        if (_running == null)
        {
            _running = start();
            return;
        }
        Dispose();
        cleared?.Invoke();
    }

    public void Dispose()
    {
        var service = _running;
        _running = null;
        service?.Dispose();
    }
}
