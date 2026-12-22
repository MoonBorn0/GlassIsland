using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using GlassIsland.App.Notch;
using Windows.Devices.Radios;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace GlassIsland.App.Dock;

/// <param name="Ink">Yazı rengi (koyu/açık panel).</param>
internal sealed record QuickLook(Brush Ink, Style Row, Style Switch);

/// <summary>Hızlı ayarlarda bir başlık satırı ve tıklanınca altında açılan ayrıntıları.</summary>
internal abstract class QuickSection : StackPanel
{
    protected readonly QuickLook Look;
    readonly TextBlock _state, _chevron;
    readonly Button _header;
    readonly DispatcherTimer _timer = new();
    bool _expanded, _reading;

    protected readonly StackPanel Body = new() { Margin = new Thickness(6, 4, 0, 6), Visibility = Visibility.Collapsed };
    protected readonly Grid Head = new();

    /// <summary>Panel kapandıysa geç gelen sonuçlar yok sayılır.</summary>
    protected bool Alive { get; private set; }

    internal event Action? Opening, CloseRequested;

    protected QuickSection(QuickLook look, string glyph, string title, int refreshSeconds)
    {
        Look = look;
        TextElement.SetForeground(this, look.Ink);
        _state = new TextBlock { FontSize = 11.5, Opacity = 0.7, TextTrimming = TextTrimming.CharacterEllipsis };
        _chevron = Icon("\uE70D", 10);
        var texts = new StackPanel { Margin = new Thickness(12, 0, 8, 0) };
        texts.Children.Add(new TextBlock { Text = title });
        texts.Children.Add(_state);
        _header = Row(Line(Icon(glyph, 16), texts, _chevron), () => Expanded = !Expanded);
        AutomationProperties.SetName(_header, title);
        Head.Children.Add(_header);
        Children.Add(Head);
        Children.Add(Body);
        _timer.Interval = TimeSpan.FromSeconds(refreshSeconds);
        _timer.Tick += (_, _) => Update();
    }

    internal void Start()
    {
        Alive = true;
        _timer.Start();
        Update();
    }

    internal void Stop()
    {
        Expanded = false;
        Alive = false;
        _timer.Stop();
    }

    internal bool Expanded
    {
        get => _expanded;
        set
        {
            if (_expanded == value || value && !_header.IsEnabled) return;
            _expanded = value;
            if (value) Opening?.Invoke();
            Body.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            _chevron.Text = value ? "\uE70E" : "\uE70D";
            OnExpanded(value);
            if (value) Update();
        }
    }

    /// <summary>Durumu arka planda yeniden okur; önceki okuma sürerken yenisi başlamaz.</summary>
    protected async void Update()
    {
        if (_reading || !Alive) return;
        _reading = true;
        try { await ReadAsync(); }
        catch (Exception e) { System.Diagnostics.Debug.WriteLine(e); }
        finally { _reading = false; }
    }

    /// <summary>Her await'ten sonra <see cref="Alive"/> ve gerekiyorsa <see cref="Expanded"/> denetlenir.</summary>
    protected abstract Task ReadAsync();
    protected virtual void OnExpanded(bool expanded) { }
    protected void ClosePanel() => CloseRequested?.Invoke();

    protected void SetState(string text) => _state.Text = text;
    protected void SetAvailable(bool available)
    {
        _header.IsEnabled = available;
        _header.Opacity = available ? 1 : 0.5;
        if (!available) Expanded = false;
    }

    // ---------- Parçalar ----------

    protected static TextBlock Icon(string glyph, double size = 14)
    {
        var icon = new TextBlock { Text = glyph, FontSize = size, VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        return icon;
    }

    protected static TextBlock Note(string text) =>
        new() { Text = text, FontSize = 12, Opacity = 0.75, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6, 6, 6, 2) };

    protected static TextBlock Caption(string text) =>
        new() { Text = text, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(6, 8, 0, 0) };

    /// <summary>Sol öğe, ortada kalan yeri dolduran öğe, sağ öğe.</summary>
    protected static DockPanel Line(UIElement? left, UIElement middle, UIElement? right)
    {
        var line = new DockPanel();
        if (left != null) { DockPanel.SetDock(left, System.Windows.Controls.Dock.Left); line.Children.Add(left); }
        if (right != null) { DockPanel.SetDock(right, System.Windows.Controls.Dock.Right); line.Children.Add(right); }
        line.Children.Add(middle);
        return line;
    }

    protected Button Row(object content, Action click)
    {
        var button = new Button { Style = Look.Row, Foreground = Look.Ink, Content = content };
        button.Click += (_, e) => { e.Handled = true; click(); }; // satırın içindeki düğme satırı da tıklamasın
        return button;
    }

    /// <summary>Listedeki satır: ad, altında isteğe bağlı küçük yazı.</summary>
    protected Button Item(string? glyph, string name, string? detail, UIElement? right, Action click)
    {
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(glyph == null ? 0 : 10, 0, 8, 0) };
        texts.Children.Add(new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = name });
        if (detail != null) texts.Children.Add(new TextBlock { Text = detail, FontSize = 11.5, Opacity = 0.7, TextWrapping = TextWrapping.Wrap });
        var row = Row(Line(glyph == null ? null : Icon(glyph), texts, right), click);
        row.Margin = new Thickness(0, 3, 0, 0);
        row.Padding = new Thickness(10, 7, 10, 7);
        AutomationProperties.SetName(row, name);
        return row;
    }

    protected Button Small(string text, Action click)
    {
        var button = Row(new TextBlock { Text = text, HorizontalAlignment = HorizontalAlignment.Center }, click);
        AutomationProperties.SetName(button, text);
        button.Margin = new Thickness(6, 0, 0, 0);
        button.Padding = new Thickness(10, 5, 10, 5);
        button.FontSize = 12;
        button.VerticalAlignment = VerticalAlignment.Center;
        button.Background = new SolidColorBrush(Color.FromArgb(0x38, 0x7D, 0x9C, 0xC8));
        return button;
    }

    // ---------- Radyo anahtarı ----------

    /// <summary>Başlık satırındaki aç/kapat anahtarı. Satırı açmadan radyoyu değiştirir.</summary>
    protected sealed class RadioSwitch
    {
        readonly QuickSection _section;
        readonly RadioKind _kind;
        readonly ToggleButton _button;
        bool _busy;

        internal bool? On { get; private set; }

        internal RadioSwitch(QuickSection section, RadioKind kind, string name)
        {
            (_section, _kind) = (section, kind);
            _button = new ToggleButton
            {
                Style = section.Look.Switch, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 6, 34, 0), IsEnabled = false
            };
            AutomationProperties.SetName(_button, name);
            _button.Click += (_, _) => Toggle(_button.IsChecked == true);
            section.Head.Children.Add(_button);
            section._chevron.Margin = new Thickness(50, 0, 0, 0);
        }

        /// <summary>false: panel kapandı ya da anahtar şu an değiştiriliyor.</summary>
        internal async Task<bool> ReadAsync()
        {
            var on = await SystemControls.GetRadioAsync(_kind);
            if (!_section.Alive || _busy) return false;
            On = on;
            _button.IsChecked = on == true;
            _button.IsEnabled = on != null;
            _section.SetAvailable(on != null);
            return true;
        }

        async void Toggle(bool on)
        {
            _busy = true;
            _button.IsEnabled = false;
            _section.SetState(on ? "Açılıyor…" : "Kapatılıyor…");
            bool done = await SystemControls.SetRadioAsync(_kind, on);
            _busy = false;
            if (!_section.Alive) return;
            _button.IsEnabled = true;
            if (done) On = on;
            else { _button.IsChecked = !on; _section.SetState("Değiştirilemedi"); return; }
            if (on) _section.Expanded = true;
            _section.Update();
        }
    }
}
