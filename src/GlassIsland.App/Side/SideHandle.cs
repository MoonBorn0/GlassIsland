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
using Path = System.Windows.Shapes.Path;
using Color = System.Windows.Media.Color;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Screen = System.Windows.Forms.Screen;

namespace GlassIsland.App.Side;

/// <summary>Ana ekranın sol kenarındaki kulp ve açtığı panel. Tıklanınca ya da içeri çekilince paneli açar.</summary>
internal sealed class SideHandle : Window, IDisposable
{
    const double Wide = 26, Tall = 148, Line = 14, Hover = 20, Radius = 11, Ear = 10;
    readonly SideStore _store;
    readonly FileShelf _shelf;
    readonly NoteList _notes;
    readonly CalendarService _calendar;
    readonly Path _fill = new(), _rim = new() { StrokeThickness = 2, IsHitTestVisible = false };
    readonly Border _grip;
    readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
    SidePanel? _panel;
    AppSettings? _settings;
    (bool Light, bool Acrylic, string GlassColor, bool English, string Removed) _look;
    System.Drawing.Rectangle _placed;
    double? _pressed;

    internal SideHandle(FileShelf shelf, NoteList notes, CalendarService calendar, SideStore store)
    {
        (_shelf, _notes, _calendar, _store) = (shelf, notes, calendar, store);
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        Background = Brushes.Transparent;
        Width = Wide;
        Height = Tall;
        // Adanın çentiği yan yatırılmış: aynı cam, aynı kenar ışığı. Soluk çizgi koyu pencerelerin üstünde kulbu belli eder.
        _grip = new Border { Width = 2, Height = 28, CornerRadius = new CornerRadius(1), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        // Yalnızca görünen şekil fareyi yakalar; kalanı arkadaki pencereye geçer.
        var area = new Grid { Cursor = System.Windows.Input.Cursors.Hand, Children = { _fill, _rim, _grip } };
        Content = area;
        Draw(Line);
        area.MouseEnter += (_, _) => Draw(Hover);
        area.MouseLeave += (_, _) => Draw(Line);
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
        _settings = settings;
        bool light = settings.LightGlass;
        // Dil, cam rengi ya da sekmeler değişince panel yeni görünümüyle baştan kurulur.
        var look = (light, settings.Acrylic, settings.GlassColor, Lang.English, settings.Removed);
        if (_panel != null && _look != look)
        {
            _panel.Close();
            _panel = null;
        }
        _look = look;
        // Dolgu adanınkiyle aynı (IslandWindow.ApplySettings).
        _fill.Fill = GlassPaint.Fill(settings, GlassPaint.SurfaceAlpha(settings))
            ?? new SolidColorBrush(light ? Color.FromArgb(settings.Acrylic ? (byte)0xD0 : (byte)0xF2, 0xF4, 0xF6, 0xFA) : Color.FromArgb(settings.Acrylic ? (byte)0xEB : (byte)0xFF, 0x0A, 0x0B, 0x0F));
        var ink = light ? Color.FromRgb(0x14, 0x16, 0x1C) : Colors.White;
        _rim.Stroke = GlassPaint.Rim(settings)
            ?? new LinearGradientBrush(Color.FromArgb(0x20, ink.R, ink.G, ink.B), Color.FromArgb(0x58, ink.R, ink.G, ink.B), 0);
        _grip.Background = new SolidColorBrush(Color.FromArgb(0x70, ink.R, ink.G, ink.B));
        _grip.Effect = GlassPaint.TextShadow(settings);
        var name = Lang.T("Kenar çubuğunu aç");
        AutomationProperties.SetName(this, name);
        Title = name;
        _timer.Start();
        Place();
    }

    void Draw(double depth)
    {
        _fill.Data = Shape(depth, outline: false);
        _rim.Data = Shape(depth, outline: true);
        // 2 px çizgiyi şekle kırpmak 1 px iç kenar ışığı verir.
        _rim.Clip = _fill.Data;
        _grip.Margin = new Thickness((depth - _grip.Width) / 2, 0, 0, 0);
    }

    static Geometry Shape(double depth, bool outline)
    {
        // Çentik üst kenar için çizilir; x ile y yer değiştirince sol kenardan çıkar.
        var shape = NotchGeometry.Build(Tall / 2, Tall - 2 * Ear, depth, Radius, Ear, outline).Clone();
        shape.Transform = new MatrixTransform(0, 1, 1, 0, 0, 0);
        shape.Freeze();
        return shape;
    }

    void OpenPanel()
    {
        _pressed = null;
        if (Screen.PrimaryScreen is not { } screen) return;
        _panel ??= new SidePanel(_store, _shelf, _notes, _calendar, _settings!);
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
