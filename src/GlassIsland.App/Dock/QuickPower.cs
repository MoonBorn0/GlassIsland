using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using GlassIsland.App.Services;

namespace GlassIsland.App.Dock;

/// <summary>Güç modu ile ekran kapanma ve uyku süreleri.</summary>
internal sealed class QuickPower(QuickLook look, Func<DockStatus> readStatus) : QuickSection(look, "\uE83F", "Güç", 3)
{
    sealed record State(PowerMode? Mode, bool OnBattery, int? Screen, int? Sleep);

    static readonly int[] Steps = [60, 120, 180, 300, 600, 900, 1200, 1800, 2700, 3600, 7200, 10800, 14400, 18000, 0];
    State? _shown;

    protected override void OnExpanded(bool expanded) => _shown = null;

    protected override async Task ReadAsync()
    {
        var state = await Task.Run(() => new State(PowerSettings.GetMode(), PowerSettings.OnBattery(), PowerSettings.GetScreenTimeout(), PowerSettings.GetSleepTimeout()));
        if (!Alive) return;
        var status = readStatus();
        SetState(string.Join(" · ", new[]
        {
            status.BatteryPercent is { } level ? $"Pil %{level}" : null, status.Charging ? "Fişte" : null, state.Mode is { } mode ? Label(mode) : null
        }.OfType<string>()));
        if (!Expanded || _shown == state) return;
        _shown = state;
        Body.Children.Clear();
        if (state.Mode is { } active)
        {
            Body.Children.Add(Caption("Güç modu"));
            var modes = new UniformGrid { Columns = 3, Margin = new Thickness(0, 4, 0, 0) };
            foreach (var choice in Enum.GetValues<PowerMode>())
            {
                var button = Small(Label(choice), () => Apply(() => PowerSettings.SetMode(choice)));
                button.Margin = new Thickness(0, 0, 4, 0);
                if (choice == active) button.Background = new SolidColorBrush(Color.FromArgb(0xA0, 0x5A, 0x8C, 0xE6));
                AutomationProperties.SetItemStatus(button, choice == active ? "Seçili" : "");
                modes.Children.Add(button);
            }
            Body.Children.Add(modes);
        }
        Body.Children.Add(Caption(state.OnBattery ? "Pildeyken" : "Prizdeyken"));
        AddTimeout("Ekranı kapat", state.Screen, PowerSettings.SetScreenTimeout);
        AddTimeout("Uyku", state.Sleep, PowerSettings.SetSleepTimeout);
    }

    void AddTimeout(string title, int? seconds, Func<int, bool> set)
    {
        if (seconds is not { } current) return;
        Button Step(string glyph, string name, int? next)
        {
            var button = Small("", () => { if (next is { } value) Apply(() => set(value)); });
            button.Content = Icon(glyph, 10);
            button.IsEnabled = next != null;
            button.Opacity = next != null ? 1 : 0.4;
            AutomationProperties.SetName(button, title + " " + name);
            return button;
        }
        // 0 (hiçbir zaman) en uzun süre sayılır; listede olmayan süre en yakın komşusuna geçer.
        static long Length(int s) => s == 0 ? long.MaxValue : s;
        var shorter = Steps.Where(s => Length(s) < Length(current)).Select(s => (int?)s).LastOrDefault();
        var longer = Steps.Where(s => Length(s) > Length(current)).Select(s => (int?)s).FirstOrDefault();
        var right = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        right.Children.Add(Step("\uE76B", "kısalt", shorter));
        right.Children.Add(new TextBlock { Text = Duration(current), Width = 92, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5 });
        right.Children.Add(Step("\uE76C", "uzat", longer));
        var line = Line(null, new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center }, right);
        line.Margin = new Thickness(6, 6, 0, 0);
        Body.Children.Add(line);
    }

    async void Apply(Func<bool> change)
    {
        await Task.Run(change);
        _shown = null;
        Update();
    }

    static string Label(PowerMode mode) => mode switch { PowerMode.Efficiency => "Verimlilik", PowerMode.Performance => "Performans", _ => "Dengeli" };

    static string Duration(int seconds) =>
        seconds == 0 ? "Hiçbir zaman" : seconds % 3600 == 0 ? $"{seconds / 3600} saat" : seconds >= 60 ? $"{seconds / 60} dk" : $"{seconds} sn";
}
