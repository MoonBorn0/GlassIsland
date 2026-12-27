namespace GlassIsland.Core;

/// <param name="Category">Windows'un aygıt türü, ör. "Input.Mouse".</param>
/// <param name="Battery">Pil yüzdesi; aygıt bildirmiyorsa null.</param>
public sealed record ConnectedDevice(string Name, string Category, int? Battery, bool Low = false);

/// <summary>Hangi bağlantıların kart olarak gösterileceğine karar verir: açılışta zaten bağlı olanlar gösterilmez.</summary>
public sealed class BluetoothTracker
{
    /// <summary>Uykudan uyanan fare ya da anlık kopma kartı yinelemesin.</summary>
    public static readonly TimeSpan RepeatGap = TimeSpan.FromMinutes(1);

    readonly Dictionary<string, (bool Connected, DateTime LostAt)> _devices = new();
    bool _listed;
    readonly Dictionary<string, bool> _batteryArmed = new(StringComparer.OrdinalIgnoreCase);

    public bool BatteryLow(string id, int? battery)
    {
        if (battery == null) return false;
        bool armed = _batteryArmed.GetValueOrDefault(id, true);
        if (battery >= 30) { _batteryArmed[id] = true; return false; }
        if (battery <= 20 && armed) { _batteryArmed[id] = false; return true; }
        return false;
    }

    /// <summary>Eşleşmiş aygıtların ilk listesi tamamlandı; bundan sonraki bağlantılar yenidir.</summary>
    public void ListCompleted() => _listed = true;

    /// <summary>true: aygıt şimdi bağlandı, kartı göster.</summary>
    public bool Update(string id, bool connected, DateTime now)
    {
        var old = _devices.GetValueOrDefault(id, (Connected: false, LostAt: DateTime.MinValue));
        _devices[id] = (connected, old.Connected && !connected && _listed ? now : old.LostAt);
        return _listed && connected && !old.Connected && now - old.LostAt >= RepeatGap;
    }

    /// <summary>Pil bilgisi aygıtın alt düğümündedir; düğümün kimliği Bluetooth adresini taşır.</summary>
    public static bool IsSameDevice(string instanceId, string address)
    {
        var plain = address.Replace(":", "");
        return plain.Length == 12 && instanceId.Contains(plain, StringComparison.OrdinalIgnoreCase);
    }
}
