using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using GlassIsland.App.Services;
using GlassIsland.Core;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using FontFamily = System.Windows.Media.FontFamily;
using UserControl = System.Windows.Controls.UserControl;
using WeatherInfo = GlassIsland.Core.Weather;

namespace GlassIsland.App.Notch;

internal partial class WorldPage : UserControl, INotchPage
{
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly DispatcherTimer _hint = new() { Interval = TimeSpan.FromSeconds(4) };
    WeatherService? _weather;
    ClockList? _clocks;
    long _minute = -1;
    bool _searching;

    public WorldPage()
    {
        InitializeComponent();
        Lang.Changed += () =>
        {
            if (!Active) return;
            HideHint();
            var now = DateTime.UtcNow;
            Rebuild(now);
            ShowWeather(now);
        };
        _timer.Tick += (_, _) => Update(DateTime.UtcNow);
        _hint.Tick += (_, _) => HideHint();
        ClockInput.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent,
            new TextChangedEventHandler((_, _) => HideHint()));
        ClockInput.Submit = AddClock;
        CityInput.Submit = text =>
        {
            if (_searching || _weather == null || string.IsNullOrWhiteSpace(text)) return false;
            // Arama başarısız olursa yazılan şehir düzeltilebilsin.
            Search(_weather, text);
            return false;
        };
    }

    public WeatherService Weather
    {
        set
        {
            if (_weather != null) _weather.Changed -= WeatherChanged;
            _weather = value;
            value.Changed += WeatherChanged;
            if (Active) Update(DateTime.UtcNow, true);
        }
    }

    public ClockList Clocks
    {
        set
        {
            if (_clocks != null) _clocks.Changed -= ClocksChanged;
            _clocks = value;
            value.Changed += ClocksChanged;
            ClocksChanged();
        }
    }

    public bool Active
    {
        get => _timer.IsEnabled;
        set
        {
            if (Active == value) return;
            _timer.IsEnabled = value;
            if (value) Update(DateTime.UtcNow, true);
            else HideHint();
        }
    }

    void Update(DateTime now, bool force = false)
    {
        long minute = now.Ticks / TimeSpan.TicksPerMinute;
        if (!force && minute == _minute) return;
        _minute = minute;
        Rebuild(now);
        ShowWeather(now);
        if (_weather != null) _ = _weather.RefreshIfStaleAsync(now);
    }

    async void Search(WeatherService service, string text)
    {
        _searching = true;
        SearchStatus.Text = Lang.T("Şehir aranıyor…");
        bool found = await service.SetCityAsync(text);
        _searching = false;
        if (found && service == _weather)
        {
            CityInput.Clear();
            if (Active && CityInput.IsKeyboardFocusWithin) CityInput.RaiseEvent(new RoutedEventArgs(EditBox.EditEnded, CityInput));
        }
        if (!Active || service != _weather) return;
        var now = DateTime.UtcNow;
        ShowWeather(now);
        if (found) await service.RefreshIfStaleAsync(now);
    }

    void WeatherChanged() => Dispatcher.BeginInvoke(() =>
    {
        if (Active) ShowWeather(DateTime.UtcNow);
    });

    void ShowWeather(DateTime now)
    {
        if (_weather == null) return;
        var city = _weather.City;
        if (city != null && _searching) return;
        ChooseCity.Visibility = city == null ? Visibility.Visible : Visibility.Collapsed;
        WeatherPanel.Visibility = city == null ? Visibility.Collapsed : Visibility.Visible;
        if (city == null)
        {
            SearchStatus.Text = _searching ? Lang.T("Şehir aranıyor…") : _weather.Error;
            return;
        }
        CityName.Text = city.Name;
        CityName.ToolTip = city.Name;
        var data = _weather.Current;
        Forecast.Visibility = data == null ? Visibility.Collapsed : Visibility.Visible;
        WeatherStatus.Text = _weather.Error ?? (data == null ? Lang.T("Hava verisi alınıyor…") : "");
        if (data == null) return;
        bool old = _weather.IsOld(now);
        Forecast.Opacity = old ? 0.5 : 1;
        if (old) WeatherStatus.Text = Lang.F("{0:HH':'mm} verisi", _weather.Updated.ToLocalTime());
        Glyph.Text = WeatherInfo.Glyph(data.Code, data.IsDay);
        Temperature.Text = $"{data.Temperature:0}°";
        Description.Text = WeatherInfo.Description(data.Code);
        Apparent.Text = Lang.F("hissedilen {0:0}°", data.Apparent);
        Today.Text = Lang.F("Bugün {0:0}° / {1:0}°", data.Days[0].Max, data.Days[0].Min);
        Tomorrow.Text = Lang.F("Yarın {0:0}° / {1:0}°", data.Days[1].Max, data.Days[1].Min);
    }

    void ClearCity_Click(object sender, RoutedEventArgs e) => _weather?.ClearCity();

    void Source_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("https://open-meteo.com/") { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }
    }

    bool AddClock(string text)
    {
        if (_clocks == null) return false;
        HideHint();
        if (_clocks.Add(text))
        {
            Scroll.ScrollToTop();
            return true;
        }
        ClockStatus.Text = WorldClock.Find(text) == null ? Lang.T("Bu şehir listede yok") :
            _clocks.Items.Count >= ClockList.Max ? Lang.T("En fazla 6 şehir eklenebilir") : Lang.T("Şehir zaten ekli");
        ClockStatus.Visibility = Visibility.Visible;
        _hint.Start();
        return false;
    }

    void HideHint()
    {
        _hint.Stop();
        ClockStatus.Visibility = Visibility.Collapsed;
    }

    void ClocksChanged()
    {
        if (Active) Rebuild(DateTime.UtcNow);
    }

    void Rebuild(DateTime now)
    {
        if (_clocks == null) return;
        Rows.Children.Clear();
        foreach (var city in _clocks.Items)
        {
            var (time, difference, day) = WorldClock.Describe(city, now, TimeZoneInfo.Local);
            var row = new DockPanel { Height = 24, Background = Brushes.Transparent };
            var remove = new Button
            {
                Style = (Style)FindResource("SmallIconButton"), FontFamily = (FontFamily)FindResource("IconFont"),
                Content = "\uE711", FontSize = 11, ToolTip = Lang.T("Kaldır"), Visibility = Visibility.Collapsed,
            };
            remove.Click += (_, _) => _clocks.Remove(city);
            row.MouseEnter += (_, _) => remove.Visibility = Visibility.Visible;
            row.MouseLeave += (_, _) => remove.Visibility = Visibility.Collapsed;
            var clock = new TextBlock
            {
                Text = time, FontWeight = FontWeights.SemiBold, FontSize = 12, VerticalAlignment = VerticalAlignment.Center,
            };
            var offset = new TextBlock
            {
                Text = day.Length == 0 ? difference : $"{difference} {day}", FontSize = 10, Opacity = 0.65,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 5, 0),
            };
            DockPanel.SetDock(remove, System.Windows.Controls.Dock.Right);
            DockPanel.SetDock(clock, System.Windows.Controls.Dock.Right);
            DockPanel.SetDock(offset, System.Windows.Controls.Dock.Right);
            row.Children.Add(remove);
            row.Children.Add(clock);
            row.Children.Add(offset);
            row.Children.Add(new TextBlock
            {
                Text = Lang.T(city.Name), ToolTip = Lang.T(city.Name), TextTrimming = TextTrimming.CharacterEllipsis,
                FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0),
            });
            Rows.Children.Add(row);
        }
    }

    void Scroll_Wheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        if (Scroll.ScrollableHeight > 0) Scroll.ScrollToVerticalOffset(Scroll.VerticalOffset - e.Delta / 2.0);
        else RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
    }
}
