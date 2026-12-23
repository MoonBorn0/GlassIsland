using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GlassIsland.App.Native;
using GlassIsland.App.Services;
using GlassIsland.Core;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Screen = System.Windows.Forms.Screen;

namespace GlassIsland.App.Side;

/// <summary>Ana ekranın sol kenarındaki kulp ve açtığı panel. Tıklanınca ya da içeri çekilince paneli açar.</summary>
internal sealed class SideHandle : Window, IDisposable
{
    const double Wide = 26, Tall = 124, Line = 14;
    readonly SideStore _store = new(SideStore.DefaultPath);
    readonly FileShelf _shelf;
    readonly NoteList _notes;
    readonly CalendarService _calendar;
    readonly Border _line, _grip;
    readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
    SidePanel? _panel;
    bool _light, _english, _enabled;
    System.Drawing.Rectangle _placed;
    double? _pressed;

    internal SideHandle(FileShelf shelf, NoteList notes, CalendarService calendar)
    {
        (_shelf, _notes, _calendar) = (shelf, notes, calendar);
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        Background = Brushes.Transparent;
        Width = Wide;
        Height = Tall;
        // Panelin camı ve çerçevesi; ortadaki çizgi koyu pencerelerin üstünde de kulbu belli eder.
        _grip = new Border { Width = 3, Height = 40, CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _line = new Border
        {
            Width = Line, CornerRadius = new CornerRadius(0, 10, 10, 0), HorizontalAlignment = HorizontalAlignment.Left,
            BorderBrush = new SolidColorBrush(Color.FromArgb(0xB0, 0x86, 0x93, 0xA9)), BorderThickness = new Thickness(0, 1, 1, 1), Child = _grip,
        };
        // Yalnızca görünen kulp fareyi yakalar; kalanı arkadaki pencereye geçer. Fare gelince alan genişler.
        var area = new Border { Width = Line, HorizontalAlignment = HorizontalAlignment.Left, Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), Child = _line, Cursor = System.Windows.Input.Cursors.Hand };
        Content = area;
        area.MouseEnter += (_, _) => { area.Width = Wide; _line.Width = 22; };
        area.MouseLeave += (_, _) => { area.Width = Line; _line.Width = Line; };
        area.MouseLeftButtonDown += (_, e) => { _pressed = e.GetPosition(this).X; area.CaptureMouse(); };
        area.MouseMove += (_, e) => { if (_pressed is { } from && e.GetPosition(this).X - from > 8) { area.ReleaseMouseCapture(); OpenPanel(); } };
        area.LostMouseCapture += (_, _) => _pressed = null;
        area.MouseLeftButtonUp += (_, _) =>
        {
            bool click = _pressed != null;
            area.ReleaseMouseCapture();
            if (click) OpenPanel();
        };
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            var style = Win32.GetWindowLongPtr(handle, Win32.GWL_EXSTYLE).ToInt64();
            Win32.SetWindowLongPtr(handle, Win32.GWL_EXSTYLE, new IntPtr(style | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE));
        };
        _timer.Tick += (_, _) => Place();
    }

    internal void Apply(AppSettings settings)
    {
        // Dil ya da cam rengi değişince panel yeni görünümüyle baştan kurulur.
        if (_panel != null && (!settings.SidePanel || _light != settings.LightGlass || _english != Lang.English))
        {
            _panel.Close();
            _panel = null;
        }
        (_light, _english, _enabled) = (settings.LightGlass, Lang.English, settings.SidePanel);
        _line.Background = _light ? Brushes.WhiteSmoke : new SolidColorBrush(Color.FromArgb(0xFA, 0x19, 0x1C, 0x24));
        _grip.Background = new SolidColorBrush(_light ? Color.FromArgb(0xB0, 0, 0, 0) : Color.FromArgb(0xD8, 0xFF, 0xFF, 0xFF));
        var name = Lang.T("Kenar çubuğunu aç");
        AutomationProperties.SetName(this, name);
        Title = name;
        _timer.IsEnabled = _enabled;
        if (_enabled) Place();
        else Hide();
    }

    void OpenPanel()
    {
        _pressed = null;
        if (Screen.PrimaryScreen is not { } screen) return;
        _panel ??= new SidePanel(_store, _shelf, _notes, _calendar, _light);
        _panel.Enter(screen);
    }

    void Place()
    {
        if (Screen.PrimaryScreen is not { } screen) return;
        var work = screen.WorkingArea;
        var monitor = Win32.MonitorFromPoint(new System.Drawing.Point(work.Left + 1, work.Top + 1), 2);
        // 3: ekranı tek başına kullanan oyun.
        bool busy = FullscreenWatcher.IsFullscreen(monitor) || Win32.SHQueryUserNotificationState(out int state) == 0 && state == 3;
        if (busy) { if (IsVisible) Hide(); return; }
        if (IsVisible && work == _placed) return;
        _placed = work;
        var handle = new WindowInteropHelper(this).EnsureHandle();
        double scale = Win32.GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1;
        int height = (int)Math.Round(Tall * scale), top = work.Top + (int)(work.Height * 0.42) - height / 2;
        if (!IsVisible) Show();
        Win32.SetWindowPos(handle, -1, work.Left, top, (int)Math.Round(Wide * scale), height, 0x10 /* NOACTIVATE */);
    }

    public void Dispose()
    {
        _timer.Stop();
        _panel?.Close();
        Close();
    }
}
