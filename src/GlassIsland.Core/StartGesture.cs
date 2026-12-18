namespace GlassIsland.Core;

/// <summary>Yalnızca tek başına bırakılan Windows tuşu Başlat'ı açar.</summary>
public sealed class StartGesture
{
    int _candidate;
    bool _chord;

    public bool Update(int key, bool down, bool modifierHeld = false)
    {
        if (key is not (0x5B or 0x5C))
        {
            if (_candidate != 0) _chord = true;
            return false;
        }
        if (down)
        {
            if (_candidate == 0)
            {
                _candidate = key;
                _chord = modifierHeld;
            }
            else if (key != _candidate) _chord = true;
            return false;
        }
        if (_candidate != key) return false;
        _candidate = 0;
        return !_chord && !modifierHeld;
    }
}
