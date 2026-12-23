using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GlassIsland.Core;
using Button = System.Windows.Controls.Button;
using Cursors = System.Windows.Input.Cursors;
using FontFamily = System.Windows.Media.FontFamily;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using UserControl = System.Windows.Controls.UserControl;

namespace GlassIsland.App.Notch;

/// <summary>Uygulamaların sesi ayrı ayrı ve çıkış cihazı seçimi.</summary>
internal partial class SoundPage : UserControl, INotchPage
{
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    readonly Dictionary<string, AppRow> _rows = new(StringComparer.OrdinalIgnoreCase);
    IReadOnlyList<(string Id, string Name)> _outputs = Array.Empty<(string, string)>();
    string? _defaultId;
    bool _active, _reading, _switching;
    int _revision;

    public SoundPage()
    {
        InitializeComponent();
        Lang.Changed += () =>
        {
            foreach (var row in _rows.Values) row.RefreshText();
        };
        _timer.Tick += (_, _) => Refresh();
    }

    public bool Active
    {
        get => _active;
        set
        {
            if (_active == value) return;
            _active = value;
            _timer.IsEnabled = value;
            if (value) Refresh();
            else ShowOutputs(false);
        }
    }

    async void Refresh()
    {
        if (!_active || _reading || _switching) return;
        _reading = true;
        int revision = _revision;
        bool busy = _rows.Values.Any(row => row.Busy);
        var mix = await Task.Run(AudioMixer.Read);
        _reading = false;
        if (!_active || revision != _revision) return;

        if (_defaultId != mix.DefaultId || !_outputs.SequenceEqual(mix.Outputs))
        {
            _defaultId = mix.DefaultId;
            _outputs = mix.Outputs;
            OutputName.Text = _outputs.FirstOrDefault(o => o.Id == _defaultId).Name;
            OutputButton.IsEnabled = _outputs.Count > 1;
            if (!OutputButton.IsEnabled) ShowOutputs(false);
            BuildOutputs();
        }

        // Okuma başlamadan önce gönderilen son değer henüz uygulanmamış olabilir.
        if (busy || _rows.Values.Any(row => row.Busy)) return;
        if (_rows.Count != mix.Apps.Count || mix.Apps.Any(app => !_rows.ContainsKey(app.App)))
        {
            Rows.Children.Clear();
            _rows.Clear();
            foreach (var app in mix.Apps)
            {
                var row = new AppRow(this, app);
                _rows.Add(app.App, row);
                Rows.Children.Add(row);
            }
        }
        for (int i = 0; i < mix.Apps.Count; i++)
        {
            var app = mix.Apps[i];
            var row = _rows[app.App];
            if (Rows.Children[i] != row)
            {
                Rows.Children.Remove(row);
                Rows.Children.Insert(i, row);
            }
            row.Update(app);
        }
        Empty.Visibility = _rows.Count == 0 && Rows.Visibility == Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;
    }

    void BuildOutputs()
    {
        Outputs.Children.Clear();
        foreach (var output in _outputs)
        {
            var content = new DockPanel { Width = 390 };
            content.Children.Add(new TextBlock
            {
                FontFamily = (FontFamily)FindResource("IconFont"), Width = 24,
                Text = output.Id == _defaultId ? "\uE73E" : "",
            });
            content.Children.Add(new TextBlock { Text = output.Name, TextTrimming = TextTrimming.CharacterEllipsis });
            var button = new Button
            {
                Style = (Style)FindResource("PanelButton"), Content = content,
                Height = 28, Margin = new Thickness(3, 0, 3, 0),
            };
            button.Click += (_, _) => SelectOutput(output.Id);
            Outputs.Children.Add(button);
        }
    }

    async void SelectOutput(string id)
    {
        if (_switching) return;
        _switching = true;
        _revision++;
        await Task.Run(() => AudioMixer.SetDefaultOutput(id));
        _switching = false;
        if (!_active) return;
        ShowOutputs(false);
        Refresh();
    }

    void Output_Click(object sender, RoutedEventArgs e) => ShowOutputs(Outputs.Visibility != Visibility.Visible);

    void ShowOutputs(bool show)
    {
        Outputs.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        Rows.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        Empty.Visibility = !show && _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Scroll.ScrollToTop();
    }

    void Scroll_Wheel(object sender, MouseWheelEventArgs e)
    {
        e.Handled = true;
        if (Scroll.ScrollableHeight > 0) Scroll.ScrollToVerticalOffset(Scroll.VerticalOffset - e.Delta / 2.0);
        else RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
    }

    sealed class AppRow : DockPanel
    {
        readonly SoundPage _page;
        readonly TextBlock _name = new() { Width = 122, Margin = new Thickness(0, 0, 8, 0), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock _percent = new() { Width = 44, FontSize = 12, Opacity = 0.65, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        readonly Button _mute = new();
        readonly Border _fill = new() { Background = Brushes.White, CornerRadius = new CornerRadius(4), HorizontalAlignment = HorizontalAlignment.Left };
        readonly Border _track = new() { Width = 200, Background = Brushes.Transparent, Cursor = Cursors.Hand };
        AppVolume _app;
        double? _next;
        bool _sending;

        public bool Busy => _track.IsMouseCaptured || _sending;

        public AppRow(SoundPage page, AppVolume app)
        {
            _page = page;
            _app = app;
            Height = 28;
            Margin = new Thickness(6, 0, 6, 0);
            _mute.Style = (Style)page.FindResource("SmallIconButton");
            _mute.FontFamily = (FontFamily)page.FindResource("IconFont");
            _mute.Click += Mute_Click;
            _track.Child = new Border
            {
                Height = 8, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.FromArgb(0x33, 128, 128, 128)),
                Child = _fill,
            };
            _track.MouseLeftButtonDown += (_, e) => { _track.CaptureMouse(); Drag(e); e.Handled = true; };
            _track.MouseMove += (_, e) => { if (_track.IsMouseCaptured) Drag(e); };
            _track.MouseLeftButtonUp += (_, e) => { _track.ReleaseMouseCapture(); e.Handled = true; };
            Children.Add(_name);
            Children.Add(_track);
            Children.Add(_percent);
            Children.Add(_mute);
        }

        public void Update(AppVolume app)
        {
            _app = app;
            _fill.Width = _track.Width * app.Volume;
            _mute.Content = app.Muted ? "\uE74F" : "\uE767";
            RefreshText();
        }

        public void RefreshText()
        {
            _name.Text = _app.App == AudioMixer.SystemSounds ? Lang.T("Sistem sesleri") : _app.App;
            _percent.Text = Lang.Percent(_app.Volume * 100);
            _mute.ToolTip = _app.Muted ? Lang.T("Sesi aç") : Lang.T("Sessize al");
        }

        async void Mute_Click(object sender, RoutedEventArgs e)
        {
            _page._revision++;
            _sending = true;
            IsEnabled = false;
            var app = _app with { Muted = !_app.Muted };
            Update(app);
            await Task.Run(() => AudioMixer.SetMuted(app.SessionIds, app.Muted));
            IsEnabled = true;
            _sending = false;
        }

        async void Drag(MouseEventArgs e)
        {
            if (!_page.Active) return;
            double volume = Math.Round(Math.Clamp(e.GetPosition(_track).X / _track.Width, 0, 1), 2);
            _page._revision++;
            Update(_app with { Volume = volume, Muted = volume == 0 && _app.Muted });
            _next = volume;
            if (_sending) return;
            _sending = true;
            _mute.IsEnabled = false;
            var ids = _app.SessionIds;
            while (_next is { } value)
            {
                _next = null;
                await Task.Run(() => AudioMixer.SetVolume(ids, value));
            }
            _mute.IsEnabled = true;
            _sending = false;
        }
    }
}
