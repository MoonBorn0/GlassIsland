using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using GlassIsland.Core;
using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using SessionManager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;

namespace GlassIsland.App.Services;

/// <summary>Windows'un medya oturumunu (Spotify, tarayıcı, vb.) izler ve kontrol eder.</summary>
internal sealed class MediaService : IDisposable
{
    readonly IslandWindow _window;
    SessionManager? _manager;
    Session? _session;
    string? _lastArtKey;
    int _updateSeq;
    bool _playing, _disposed;
    volatile bool _timelineDirty = true;
    (TimeSpan Position, TimeSpan Duration, DateTimeOffset At) _timeline;

    public MediaService(IslandWindow window)
    {
        _window = window;
        window.PlayPauseRequested += PlayPause;
        window.NextRequested += Next;
        window.PreviousRequested += Previous;
        window.SeekRequested += Seek;
        window.ReadTimeline = ReadTimeline;
    }

    void PlayPause() => Run(s => s.TryTogglePlayPauseAsync().AsTask());
    void Next() => Run(s => s.TrySkipNextAsync().AsTask());
    void Previous() => Run(s => s.TrySkipPreviousAsync().AsTask());
    void Seek(TimeSpan position) => Run(s => s.TryChangePlaybackPositionAsync(position.Ticks).AsTask());

    /// <summary>Oynatıcı konumu yalnızca arada bir bildirir; aradaki süre saatle tamamlanır. Süre bilinmiyorsa null.</summary>
    Notch.MediaTimeline? ReadTimeline()
    {
        if (_session is not { } session) return null;
        try
        {
            if (_timelineDirty)
            {
                _timelineDirty = false;
                var t = session.GetTimelineProperties();
                _timeline = (t.Position - t.StartTime, t.EndTime - t.StartTime, t.LastUpdatedTime);
            }
        }
        catch { return null; /* oturum kapanmış olabilir */ }
        if (_timeline.Duration <= TimeSpan.Zero) return null;
        var position = _playing ? _timeline.Position + (DateTimeOffset.UtcNow - _timeline.At) : _timeline.Position;
        if (position < TimeSpan.Zero) position = TimeSpan.Zero;
        return new(position > _timeline.Duration ? _timeline.Duration : position, _timeline.Duration);
    }

    public async void Start()
    {
        try
        {
            _manager = await SessionManager.RequestAsync();
            _manager.CurrentSessionChanged += OnSessionChanged;
            _window.Dispatcher.Invoke(Attach);
        }
        catch { /* Medya API'si yok: müzik özelliği kapalı */ }
    }

    void OnSessionChanged(SessionManager sender, object args) => _window.Dispatcher.BeginInvoke(Attach);

    void Attach()
    {
        if (_disposed) return;
        if (_session != null)
        {
            _session.MediaPropertiesChanged -= OnChanged;
            _session.PlaybackInfoChanged -= OnChanged;
            _session.TimelinePropertiesChanged -= OnTimeline;
        }
        _session = _manager?.GetCurrentSession();
        if (_session == null)
        {
            _lastArtKey = null;
            _window.Machine.SetMedia(null);
            _window.SetSong(null);
            _window.SetArtwork(null);
            _window.Refresh();
            return;
        }
        _session.MediaPropertiesChanged += OnChanged;
        _session.PlaybackInfoChanged += OnChanged;
        _session.TimelinePropertiesChanged += OnTimeline;
        _timelineDirty = true;
        _ = UpdateAsync();
    }

    void OnTimeline(Session sender, object args) => _timelineDirty = true;

    void OnChanged(Session sender, object args) => _ = UpdateAsync();

    async Task UpdateAsync()
    {
        var session = _session;
        if (session == null) return;
        int seq = System.Threading.Interlocked.Increment(ref _updateSeq);
        string? lastArtKey = _lastArtKey;
        GlobalSystemMediaTransportControlsSessionMediaProperties? props = null;
        GlobalSystemMediaTransportControlsSessionPlaybackInfo? playback = null;
        Windows.Storage.Streams.IRandomAccessStreamReference? thumbnail = null;
        try
        {
            props = await session.TryGetMediaPropertiesAsync();
            playback = session.GetPlaybackInfo();
            thumbnail = props?.Thumbnail;
            var status = playback?.PlaybackStatus;
            bool closed = status is null or GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed;
            bool playing = status == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            MediaInfo? info = closed || props == null || string.IsNullOrWhiteSpace(props.Title)
                ? null
                : new MediaInfo(props.Title, props.Artist ?? "", playing,
                    VideoMirror.IsPlayerVideo(session.SourceAppUserModelId, playback?.PlaybackType == Windows.Media.MediaPlaybackType.Video),
                    session.SourceAppUserModelId?.Equals("Chrome", StringComparison.OrdinalIgnoreCase) == true
                    || session.SourceAppUserModelId?.StartsWith("Chrome.", StringComparison.OrdinalIgnoreCase) == true
                    || session.SourceAppUserModelId?.StartsWith("Chrome_", StringComparison.OrdinalIgnoreCase) == true);

            BitmapImage? art = null;
            // Kapak çoğu zaman başlıktan sonra ayrı bir olayla gelir: kapak olup olmadığı da anahtarın parçası.
            string artKey = $"{props?.Title}|{props?.Artist}|{props?.AlbumTitle}|{thumbnail != null}";
            bool artChanged = artKey != lastArtKey;
            if (artChanged && info != null && thumbnail != null)
                art = await LoadThumbnailAsync(thumbnail);

            await _window.Dispatcher.InvokeAsync(() =>
            {
                // Parça atlarken birden çok olay gelir; yalnızca en yeni sonucu uygula.
                if (session != _session || seq != _updateSeq) return;
                _playing = playing;
                _timelineDirty = true;
                _window.Machine.SetMedia(info);
                _window.SetSong(info == null ? null : Lyrics.QueryFor(info.Title, info.Artist, session.SourceAppUserModelId ?? "", playback?.PlaybackType == Windows.Media.MediaPlaybackType.Music));
                if (info == null) { _window.SetArtwork(null); _lastArtKey = null; }
                else if (artChanged) { _window.SetArtwork(art); _lastArtKey = artKey; }
                _window.Refresh();
            });
        }
        catch { /* oturum kapanmış olabilir */ }
        finally
        {
            // Her güncellemede yeni gelen bu nesneleri hemen bırak (PlaybackInfo değil: Windows hep aynısını verir): .NET'in sonlandırıcı iş parçacığında
            // bırakması (WinRT.IObjectReference.Finalize) bir kez uygulamayı bellek hatasıyla çökertti.
            Release(thumbnail);
            Release(props);
        }
    }

    static void Release(object? winrt)
    {
        try { (winrt as WinRT.IWinRTObject)?.NativeObject.Dispose(); } catch { }
    }

    static async Task<BitmapImage?> LoadThumbnailAsync(Windows.Storage.Streams.IRandomAccessStreamReference reference)
    {
        try
        {
            using var winStream = await reference.OpenReadAsync();
            using var stream = winStream.AsStreamForRead();
            var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            buffer.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 128;
            image.StreamSource = buffer;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch { return null; }
    }

    async void Run(Func<Session, Task<bool>> command)
    {
        try { if (_session is { } s) await command(s); } catch { }
    }

    public void Dispose()
    {
        _disposed = true;
        _window.PlayPauseRequested -= PlayPause;
        _window.NextRequested -= Next;
        _window.PreviousRequested -= Previous;
        _window.SeekRequested -= Seek;
        _window.ReadTimeline = null;
        if (_manager != null) _manager.CurrentSessionChanged -= OnSessionChanged;
        if (_session != null)
        {
            _session.MediaPropertiesChanged -= OnChanged;
            _session.PlaybackInfoChanged -= OnChanged;
            _session.TimelinePropertiesChanged -= OnTimeline;
            _session = null; // yarım kalan UpdateAsync sonucunu uygulamasın
        }
    }
}
