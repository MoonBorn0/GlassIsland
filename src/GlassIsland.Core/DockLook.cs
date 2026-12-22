namespace GlassIsland.Core;

/// <summary>Dock'un biçimi: eski yüzen cam, alt kenara yapışık çentik ya da üç ayrı kapsül.</summary>
public enum DockStyle { Floating, Notch, Islands }

public static class DockLook
{
    /// <summary>Bu ekranda açık uygulama varken alt çentik, yokken üç ada; eski görünüm seçiliyse her zaman yüzen cam.</summary>
    public static DockStyle StyleFor(bool floating, bool anyRunning) =>
        floating ? DockStyle.Floating : anyRunning ? DockStyle.Notch : DockStyle.Islands;

    /// <summary>Çalışanlar önce; her iki grupta da arka uç sırasını korur. Ayırıcı yoksa dizin -1'dir.</summary>
    public static (List<T> Items, int DividerIndex) RunningFirst<T>(IEnumerable<T> items, Func<T, bool> running)
    {
        var open = new List<T>();
        var pins = new List<T>();
        foreach (var item in items)
            (running(item) ? open : pins).Add(item);
        int divider = open.Count > 0 && pins.Count > 0 ? open.Count : -1;
        open.AddRange(pins);
        return (open, divider);
    }

    /// <summary>
    /// Bir grubun içinde sürüklenen öğenin sabitler listesindeki yeni yeri. İki liste de sürüklenen öğeyi içermez;
    /// <paramref name="slot"/> grubun içindeki yeni sıradır.
    /// </summary>
    public static int PinIndex(IReadOnlyList<string> pins, IReadOnlyList<string> group, int slot)
    {
        if (group.Count == 0) return pins.Count;
        int Find(string id) => Enumerable.Range(0, pins.Count).First(i => pins[i] == id);
        return slot < group.Count ? Find(group[Math.Max(0, slot)]) : Find(group[^1]) + 1;
    }
}
