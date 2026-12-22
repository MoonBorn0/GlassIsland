using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using GlassIsland.App.Services;
using Windows.Devices.Radios;

namespace GlassIsland.App.Dock;

/// <summary>Bluetooth: aç/kapat, eşleşmiş aygıtlar, ses aygıtını bağlama/kesme, yeni aygıt eşleştirme.</summary>
internal sealed class QuickBluetooth : QuickSection
{
    readonly RadioSwitch _radio;
    readonly StackPanel _top = new(), _rows = new();
    IReadOnlyList<BluetoothItem>? _shown;
    IReadOnlyList<BluetoothCandidate> _candidates = [];
    BluetoothFinder? _finder;
    TaskCompletionSource<bool>? _answer;
    string? _busy, _failed;

    internal QuickBluetooth(QuickLook look) : base(look, "\uE702", "Bluetooth", 4)
    {
        _radio = new RadioSwitch(this, RadioKind.Bluetooth, "Bluetooth aç/kapat");
        Body.Children.Add(_top);
        Body.Children.Add(new ScrollViewer { MaxHeight = 236, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _rows });
    }

    protected override void OnExpanded(bool expanded)
    {
        StopFinder();
        _shown = null;
        _failed = null;
        _rows.Children.Clear();
        _top.Children.Clear();
        if (expanded) _top.Children.Add(Note(_radio.On == false ? "Bluetooth kapalı." : "Cihazlar okunuyor…"));
    }

    protected override async Task ReadAsync()
    {
        if (!await _radio.ReadAsync()) return;
        if (_radio.On != true)
        {
            SetState(_radio.On == null ? "Yok" : "Kapalı");
            if (Expanded) OnExpanded(true);
            return;
        }
        var items = await BluetoothDevices.ReadAsync();
        if (!Alive || _radio.On != true) return;
        var connected = items.Where(i => i.Connected).Select(i => i.Name).ToArray();
        SetState(connected.Length > 0 ? string.Join(", ", connected) : "Bağlı cihaz yok");
        if (!Expanded || _finder != null || _busy != null || _shown != null && _shown.SequenceEqual(items)) return;
        _shown = items;
        Render();
    }

    void Render()
    {
        _top.Children.Clear();
        _rows.Children.Clear();
        if (_shown == null) return;
        foreach (var item in _shown)
        {
            bool busy = _busy == item.Id;
            var detail = busy ? (item.Connected ? "Kesiliyor…" : "Bağlanıyor…")
                : item.Id == _failed ? (item.Connected ? "Kesilemedi" : "Bağlanılamadı; cihaz açık ve yakında mı?")
                : item.Connected ? "Bağlı" + (item.Battery is { } level ? $" · %{level}" : "")
                : item.CanConnect ? "Bağlı değil" : "Cihazı açınca kendiliğinden bağlanır";
            var action = item.CanConnect && !busy ? Small(item.Connected ? "Kes" : "Bağlan", () => Toggle(item)) : null;
            _rows.Children.Add(Item(Glyph(item.Category), item.Name, detail, action, () => { if (item.CanConnect && !item.Connected) Toggle(item); }));
        }
        if (_shown.Count == 0) _top.Children.Add(Note("Eşleşmiş cihaz yok."));
        _rows.Children.Add(Item("\uE710", "Yeni cihaz ekle", null, null, StartFinder));
    }

    static string Glyph(string category) =>
        category.StartsWith("Input.Mouse", StringComparison.Ordinal) ? "\uE962"
        : category.StartsWith("Input.Keyboard", StringComparison.Ordinal) ? "\uE765"
        : category.StartsWith("Input.Gaming", StringComparison.Ordinal) ? "\uE7FC"
        : category.StartsWith("Communication.Headset", StringComparison.Ordinal) || category.StartsWith("Audio", StringComparison.Ordinal) ? "\uE7F6"
        : category.StartsWith("Communication.Phone", StringComparison.Ordinal) ? "\uE8EA" : "\uE702";

    async void Toggle(BluetoothItem item)
    {
        if (_busy != null) return;
        (_busy, _failed) = (item.Id, null);
        Render();
        bool done = await BluetoothDevices.SetConnectedAsync(item, !item.Connected);
        _busy = null;
        if (!Alive || !Expanded || _finder != null) return;
        if (!done) _failed = item.Id;
        else _shown = null;
        Render();
        Update();
    }

    // ---------- Yeni aygıt ----------

    void StartFinder()
    {
        if (_busy != null) return;
        _candidates = [];
        var finder = _finder = new BluetoothFinder();
        finder.Changed += list => Dispatcher.BeginInvoke(() =>
        {
            if (_finder != finder || _candidates.SequenceEqual(list)) return;
            _candidates = list;
            if (_busy == null) RenderFinder();
        });
        RenderFinder();
        finder.Start();
    }

    void StopFinder()
    {
        _answer?.TrySetResult(false);
        _answer = null;
        if (_finder == null) return;
        _finder.Dispose();
        _finder = null;
        _busy = null;
    }

    void RenderFinder(string? message = null)
    {
        _top.Children.Clear();
        _rows.Children.Clear();
        _rows.Children.Add(Item("\uE72B", "Geri", null, null, () => { StopFinder(); _shown = null; Update(); }));
        _top.Children.Add(Note(message ?? "Cihazı eşleştirme moduna alın. Bulunanlar burada görünür; eşleştirmek için tıklayın."));
        foreach (var device in _candidates)
            _rows.Children.Add(Item(Glyph(device.Category), device.Name, _busy == device.Id ? "Eşleştiriliyor…" : null, null, () => Pair(device)));
    }

    async void Pair(BluetoothCandidate device)
    {
        if (_busy != null || _finder is not { } finder) return;
        _busy = device.Id;
        RenderFinder();
        bool done = await finder.PairAsync(device, question => Dispatcher.Invoke(() => Ask(finder, question)));
        if (!Alive || _finder != finder) return;
        _busy = _failed = null;
        _answer = null;
        RenderFinder(done ? device.Name + " eklendi." : device.Name + " eşleştirilemedi. Eşleştirme modunda olduğundan emin olup yeniden deneyin.");
    }

    Task<bool> Ask(BluetoothFinder finder, PairingQuestion question)
    {
        if (!Alive || _finder != finder) return Task.FromResult(false);
        _top.Children.Clear();
        if (question.TypeOnDevice)
        {
            _top.Children.Add(Note($"{question.DeviceName} üzerinde şu kodu yazıp Enter'a basın: {question.Pin}"));
            return Task.FromResult(true);
        }
        var answer = _answer = new TaskCompletionSource<bool>();
        _top.Children.Add(Note($"Kod iki cihazda da {question.Pin} mı?"));
        var buttons = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) };
        buttons.Children.Add(Small("Evet", () => answer.TrySetResult(true)));
        buttons.Children.Add(Small("Hayır", () => answer.TrySetResult(false)));
        _top.Children.Add(buttons);
        return answer.Task;
    }
}
