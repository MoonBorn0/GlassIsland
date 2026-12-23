namespace GlassIsland.Core;

/// <summary>Yalnızca tek başına bırakılan Windows tuşu Başlat'ı açar.</summary>
public sealed class StartGesture
{
    int _candidate;
    bool _chord;

    /// <param name="repeat">Tuş zaten basılıydı: basılı tutarken gelen yineleme.</param>
    public bool Update(int key, bool down, bool modifierHeld = false, bool repeat = false)
    {
        if (key is not (0x5B or 0x5C))
        {
            // Yalnızca basış: hızlı yazarken önceki harfin bırakılması birleşim değildir.
            if (down && _candidate != 0) _chord = true;
            return false;
        }
        if (down)
        {
            // Bırakılışı görülmemiş eski basış (Win+L, yönetici penceresi) yenisini yutmasın.
            if (_candidate == 0 || (key == _candidate && !repeat))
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
