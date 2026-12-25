namespace GlassIsland.Core;

public enum TouchEdgeAction { Volume, Brightness, Seek, PlayPause, Mute }
/// <summary>FirstTap: çift dokunmanın ilki; bir şey yapmaz ama tıklaması ekrana geçmemeli.</summary>
public enum TouchEdgePhase { Start, Move, End, Tap, FirstTap }

/// <summary>Yüzeye dokunan parmakların pedin sol üstünden milimetre cinsinden konumu.</summary>
public readonly record struct TouchContact(int Id, double X, double Y, bool Confident = true);

/// <summary>Bir kenar hareketi olayı; Delta imzalı ped uzunluğu oranıdır.</summary>
public readonly record struct TouchEdgeEvent(TouchEdgePhase Phase, TouchEdgeAction Action, double Delta = 0);

/// <param name="enabled">Hangi hareketlerin açık olduğu; kapalı kenar imlece bırakılır. Seek, duraklatma dokunmasını da kapsar.</param>
public sealed class TouchEdgeTracker(double width, double height, Func<TouchEdgeAction, bool>? enabled = null)
{
    const double SideStripMm = 8;
    const double BottomStripMm = 8;
    const double TopRightCornerMm = 14;
    const double ClaimDistanceMm = 3;
    const double AxisDominance = 1.5;
    const long TapLimitMs = 250;
    const long RestingLimitMs = 600;
    const long DoubleTapLimitMs = 400;

    enum State { Idle, Undecided, Claimed, Rejected }

    State _state;
    int _id;
    double _landX, _landY, _lastX, _lastY;
    long _landTime;
    TouchEdgeAction _action;
    bool _cornerTap;
    bool _hasFirstCornerTap;
    long _firstCornerLift;
    bool _holding;

    /// <summary>Parmak kenara değdiği andan hareket reddedilene ya da parmak kalkana dek: imleç yerinde durmalı.</summary>
    public bool Holding => _holding;

    public TouchEdgeEvent? Feed(IReadOnlyList<TouchContact> contacts, bool pressed, long timeMs)
    {
        if (contacts is null || contacts.Count == 0)
        {
            if (_state == State.Claimed)
            {
                _state = State.Idle;
                _holding = false;
                return new(TouchEdgePhase.End, _action);
            }

            if (_state == State.Undecided)
            {
                bool tap = Elapsed(timeMs, _landTime) <= TapLimitMs;
                TouchEdgeEvent? result = null;
                if (tap && _action == TouchEdgeAction.Seek)
                    result = new(TouchEdgePhase.Tap, TouchEdgeAction.PlayPause);
                else if (tap && _cornerTap)
                {
                    if (_hasFirstCornerTap && Elapsed(_landTime, _firstCornerLift) <= DoubleTapLimitMs)
                    {
                        result = new(TouchEdgePhase.Tap, TouchEdgeAction.Mute);
                        _hasFirstCornerTap = false;
                    }
                    else
                    {
                        _hasFirstCornerTap = true;
                        _firstCornerLift = timeMs;
                        result = new(TouchEdgePhase.FirstTap, TouchEdgeAction.Mute);
                    }
                }

                _state = State.Idle;
                _holding = false;
                return result;
            }

            _state = State.Idle;
            _holding = false;
            return null;
        }

        if (_state == State.Rejected) return null;
        if (_state == State.Idle)
        {
            if (contacts.Count != 1)
            {
                _state = State.Rejected;
                return null;
            }
            var contact = contacts[0];
            if (!contact.Confident || pressed)
            {
                _state = State.Rejected;
                return null;
            }
            _id = contact.Id;
            _landX = _lastX = contact.X;
            _landY = _lastY = contact.Y;
            _landTime = timeMs;
            var action = LandingAction(contact.X, contact.Y, out _cornerTap);
            _action = action ?? default;
            _state = action != null ? State.Undecided : State.Rejected;
            _holding = _state == State.Undecided;
            return null;
        }

        if (contacts.Count != 1 || pressed || !contacts[0].Confident)
            return Reject();

        var current = contacts[0];
        if (current.Id != _id) return Reject();
        if (_state == State.Claimed)
        {
            double delta = _action == TouchEdgeAction.Seek
                ? (current.X - _lastX) / width
                : (_lastY - current.Y) / height;
            _lastX = current.X;
            _lastY = current.Y;
            return delta == 0 ? null : new(TouchEdgePhase.Move, _action, delta);
        }

        if (Elapsed(timeMs, _landTime) > RestingLimitMs)
            return Reject();

        double dx = current.X - _landX;
        double dy = current.Y - _landY;
        double distance = Math.Sqrt(dx * dx + dy * dy);
        if (distance >= ClaimDistanceMm)
        {
            if (_cornerTap && (_landX < width - SideStripMm || !Enabled(TouchEdgeAction.Volume))) return Reject();
            double along = _action == TouchEdgeAction.Seek ? Math.Abs(dx) : Math.Abs(dy);
            double across = _action == TouchEdgeAction.Seek ? Math.Abs(dy) : Math.Abs(dx);
            if (along < AxisDominance * across) return Reject();
            _state = State.Claimed;
            _lastX = current.X;
            _lastY = current.Y;
            return new(TouchEdgePhase.Start, _action);
        }

        _lastX = current.X;
        _lastY = current.Y;
        return null;
    }

    /// <summary>Devam eden hareketi ve çift dokunma bilgisini temizler.</summary>
    public void Reset()
    {
        _state = State.Idle;
        _holding = false;
        _hasFirstCornerTap = false;
    }

    TouchEdgeEvent? Reject()
    {
        bool wasClaimed = _state == State.Claimed;
        _state = State.Rejected;
        _holding = false;
        return wasClaimed ? new(TouchEdgePhase.End, _action) : null;
    }

    /// <summary>Parmağın değdiği yerin hareketi; kenar değilse ya da kenar kapalıysa null.</summary>
    TouchEdgeAction? LandingAction(double x, double y, out bool cornerTap)
    {
        cornerTap = x >= width - TopRightCornerMm && y <= TopRightCornerMm && Enabled(TouchEdgeAction.Mute);
        if (cornerTap) return TouchEdgeAction.Volume;
        if (x >= width - SideStripMm && Enabled(TouchEdgeAction.Volume)) return TouchEdgeAction.Volume;
        if (x <= SideStripMm && Enabled(TouchEdgeAction.Brightness)) return TouchEdgeAction.Brightness;
        if (y >= height - BottomStripMm && Enabled(TouchEdgeAction.Seek)) return TouchEdgeAction.Seek;
        return null;
    }

    bool Enabled(TouchEdgeAction action) => enabled?.Invoke(action) ?? true;

    static long Elapsed(long now, long then) => now < then ? 0 : now - then;
}

/// <summary>Bir parmak raporlayan Precision Touchpad çerçevelerini birleştirir.</summary>
public sealed class TouchFrameAssembler
{
    TouchContact[] _buffer = new TouchContact[4];
    int _expected, _received;
    readonly FrameView _frame = new();

    /// <summary>Çerçeve raporlarını birleştirir; tamamlanmayan çerçeve için null döner.</summary>
    public IReadOnlyList<TouchContact>? Add(int contactCount, TouchContact contact, bool touching)
    {
        if (contactCount > 0)
        {
            _expected = contactCount;
            _received = 0;
            _frame.Count = 0;
            if (_buffer.Length < contactCount) Array.Resize(ref _buffer, contactCount);
            _frame.Buffer = _buffer;
        }
        else if (_expected == 0)
            return null;

        if (touching) _buffer[_frame.Count++] = contact;
        _received++;
        if (_received < _expected) return null;

        _expected = 0;
        _received = 0;
        return _frame;
    }

    // Saniyede yüzden çok çerçeve gelir; hep aynı nesne kullanılır ve sonraki rapora kadar geçerlidir.
    sealed class FrameView : IReadOnlyList<TouchContact>
    {
        public TouchContact[] Buffer = [];
        public int Count { get; set; }
        public TouchContact this[int index] => index >= 0 && index < Count ? Buffer[index] : throw new ArgumentOutOfRangeException(nameof(index));
        public IEnumerator<TouchContact> GetEnumerator()
        {
            for (int i = 0; i < Count; i++) yield return Buffer[i];
        }
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
