using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GlassIsland.App.Native;
using GlassIsland.Core;
using Clipboard = System.Windows.Clipboard;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;
using Rectangle = System.Drawing.Rectangle;

namespace GlassIsland.App.Capture;

/// <summary>Bir ekranı örten donmuş görüntü. Ölçülerin hepsi o ekranın pikselleridir.</summary>
internal partial class SnipWindow : Window
{
    const int ClickSlop = 4;

    readonly SnipMode _mode;
    readonly FileShelf _shelf;
    readonly BitmapSource _image;
    readonly IReadOnlyList<Rectangle> _windows;
    Point? _start;
    Int32Rect _selection;
    double _scale = 1;
    bool _busy;

    internal Rectangle Monitor { get; }

    internal SnipWindow(SnipMode mode, FileShelf shelf, Rectangle monitor, BitmapSource image, IReadOnlyList<Rectangle> windows)
    {
        (_mode, _shelf, Monitor, _image, _windows) = (mode, shelf, monitor, image, windows);
        InitializeComponent();
        Screenshot.Source = image;
        Root.Width = Screenshot.Width = monitor.Width;
        Root.Height = Screenshot.Height = monitor.Height;
        ShowSelection();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        Closed += (_, _) => Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        // Başka bir programa geçildiyse kapan; odak öbür ekrandaki örtüye geçtiyse kalsın.
        Deactivated += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            Win32.GetWindowThreadProcessId(Win32.GetForegroundWindow(), out uint process);
            if (process != 0 && process != Environment.ProcessId) Snip.Close();
        });
    }

    void OnDisplayChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(Snip.Close);

    /// <summary>Pencereyi ekranın tam üstüne koyar.</summary>
    internal void Cover()
    {
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        long style = Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE).ToInt64();
        Win32.SetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE, new IntPtr(style | Win32.WS_EX_TOOLWINDOW));
        Place();
        Show();
        Place(); // başka ölçekli ekrana geçerken WPF pencereyi bir kez kendisi boyutlandırır
        ApplyScale(VisualTreeHelper.GetDpi(this).DpiScaleX);

        void Place() => Win32.SetWindowPos(hwnd, -1 /* HWND_TOPMOST */, Monitor.Left, Monitor.Top, Monitor.Width, Monitor.Height, 0x10 /* NOACTIVATE */);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        ApplyScale(newDpi.DpiScaleX);
    }

    void ApplyScale(double scale)
    {
        _scale = scale;
        Root.LayoutTransform = new ScaleTransform(1 / scale, 1 / scale);
        Bar.LayoutTransform = Size.LayoutTransform = new ScaleTransform(scale, scale);
    }

    internal void TakeFocus()
    {
        Win32.FocusWindow(new WindowInteropHelper(this).Handle);
        Activate();
        Focus();
    }

    // ---------- Seçim ----------

    void Root_Down(object sender, MouseButtonEventArgs e)
    {
        if (_busy) return;
        _start = e.GetPosition(Root);
        Bar.Visibility = Visibility.Collapsed;
        Root.CaptureMouse();
    }

    void Root_Move(object sender, MouseEventArgs e)
    {
        if (_start is not { } start) return;
        _selection = Between(start, e.GetPosition(Root));
        ShowSelection();
    }

    async void Root_Up(object sender, MouseButtonEventArgs e)
    {
        if (_start is not { } start) return;
        _start = null;
        Root.ReleaseMouseCapture();
        var end = e.GetPosition(Root);
        _selection = Math.Abs(end.X - start.X) < ClickSlop && Math.Abs(end.Y - start.Y) < ClickSlop ? WindowAt(end) : Between(start, end);
        ShowSelection();
        if (_mode == SnipMode.Text) await CopyText();
        else ShowBar();
    }

    Int32Rect Between(Point a, Point b)
    {
        int left = Clamp(Math.Min(a.X, b.X), Monitor.Width - 1), right = Clamp(Math.Max(a.X, b.X), Monitor.Width);
        int top = Clamp(Math.Min(a.Y, b.Y), Monitor.Height - 1), bottom = Clamp(Math.Max(a.Y, b.Y), Monitor.Height);
        return new(left, top, Math.Max(1, right - left), Math.Max(1, bottom - top));
        static int Clamp(double value, int max) => (int)Math.Clamp(Math.Round(value), 0, max);
    }

    /// <summary>Tıklanan pencerenin bu ekrandaki kısmı; pencere yoksa bütün ekran.</summary>
    Int32Rect WindowAt(Point point)
    {
        var at = new System.Drawing.Point(Monitor.Left + (int)point.X, Monitor.Top + (int)point.Y);
        var found = _windows.FirstOrDefault(w => w.Contains(at), Monitor);
        found.Intersect(Monitor);
        return new(found.Left - Monitor.Left, found.Top - Monitor.Top, found.Width, found.Height);
    }

    void ShowSelection()
    {
        var hole = new Rect(_selection.X, _selection.Y, _selection.Width, _selection.Height);
        var dim = new GeometryGroup { FillRule = FillRule.EvenOdd };
        dim.Children.Add(new RectangleGeometry(new Rect(0, 0, Monitor.Width, Monitor.Height)));
        if (!_selection.IsEmpty) dim.Children.Add(new RectangleGeometry(hole));
        Dim.Data = dim;
        Frame.Visibility = Size.Visibility = _selection.IsEmpty ? Visibility.Collapsed : Visibility.Visible;
        if (_selection.IsEmpty) return;
        Move(Frame, hole.X - 2, hole.Y - 2);
        (Frame.Width, Frame.Height) = (hole.Width + 4, hole.Height + 4);
        SizeText.Text = $"{_selection.Width} × {_selection.Height}";
        Size.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double above = hole.Top - Size.DesiredSize.Height - 8;
        Move(Size, Math.Min(hole.Left, Monitor.Width - Size.DesiredSize.Width), above >= 0 ? above : hole.Top + 8);
    }

    static void Move(UIElement element, double x, double y)
    {
        Canvas.SetLeft(element, x);
        Canvas.SetTop(element, y);
    }

    /// <summary>Seçimin altında, sığmazsa üstünde, o da olmazsa içinde.</summary>
    void ShowBar(string? message = null)
    {
        Actions.Visibility = message == null ? Visibility.Visible : Visibility.Collapsed;
        Message.Visibility = message == null ? Visibility.Collapsed : Visibility.Visible;
        Message.Text = message ?? "";
        Bar.Visibility = Visibility.Visible;
        Bar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double width = Bar.DesiredSize.Width, height = Bar.DesiredSize.Height, gap = 10 * _scale;
        double bottom = _selection.Y + _selection.Height, y = bottom + gap;
        if (y + height > Monitor.Height) y = _selection.Y - gap - height;
        if (y < 0) y = Math.Max(0, Math.Min(bottom, Monitor.Height) - height - gap);
        else if (y < _selection.Y) Size.Visibility = Visibility.Collapsed; // üstteki boyut yazısının yerini alır
        Move(Bar, Math.Clamp(_selection.X + _selection.Width - width, 0, Math.Max(0, Monitor.Width - width)), y);
    }

    // Çubuğun üstüne basmak yeni seçim başlatmasın.
    void Bar_Down(object sender, MouseButtonEventArgs e) => e.Handled = true;

    // ---------- Eylemler ----------

    BitmapSource Selected()
    {
        // Kopya: panoya ya da dosyaya giden görüntü bütün ekranı bellekte tutmasın.
        var cropped = new WriteableBitmap(new CroppedBitmap(_image, _selection));
        cropped.Freeze();
        return cropped;
    }

    void Copy_Click(object sender, RoutedEventArgs e) => _ = CopyImage();
    void Shelf_Click(object sender, RoutedEventArgs e) => _ = SaveToShelf();
    void Text_Click(object sender, RoutedEventArgs e) => _ = CopyText();
    void Cancel_Click(object sender, RoutedEventArgs e) => Snip.Close();
    void Root_Cancel(object sender, MouseButtonEventArgs e) => Snip.Close();

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape) Snip.Close();
        else if (Bar.IsVisible && (e.Key == Key.Enter || e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control)) _ = CopyImage();
    }

    Task CopyImage() => Run(async () =>
    {
        var image = Selected();
        await SetClipboard(data => data.SetImage(image));
        Snip.Close();
    });

    Task SaveToShelf() => Run(async () =>
    {
        var image = Selected();
        var path = await Task.Run(() => Save(image));
        _shelf.Add([path]);
        Snip.Close();
    });

    static string Save(BitmapSource image)
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "GlassIsland");
        Directory.CreateDirectory(folder);
        var name = Path.Combine(folder, Lang.T("Ekran görüntüsü") + $" {DateTime.Now:yyyy-MM-dd HH.mm.ss}");
        var path = name + ".png";
        for (int i = 2; File.Exists(path); i++) path = $"{name} ({i}).png";
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var file = File.Create(path);
        encoder.Save(file);
        return path;
    }

    Task CopyText() => Run(async () =>
    {
        var text = await TextReader.ReadAsync(Selected());
        if (text == null)
        {
            await Tell(Lang.T("Windows'ta yazı tanıma dili yüklü değil"));
            return;
        }
        if (text.Length == 0)
        {
            await Tell(Lang.T("Yazı bulunamadı"));
            return;
        }
        await SetClipboard(data => data.SetText(text));
        ShowBar(Lang.T("Yazı kopyalandı") + ": " + text.ReplaceLineEndings(" "));
        await Task.Delay(1200);
        Snip.Close();
    });

    async Task Tell(string message)
    {
        ShowBar(message);
        await Task.Delay(1800);
        if (_mode == SnipMode.Choose) ShowBar();
        else Bar.Visibility = Visibility.Collapsed;
    }

    /// <summary>Aynı anda tek eylem; hata çubukta gösterilir.</summary>
    async Task Run(Func<Task> action)
    {
        if (_busy) return;
        _busy = true;
        try { await action(); }
        catch (Exception e) { await Tell(e.Message); }
        finally { _busy = false; }
    }

    static async Task SetClipboard(Action<System.Windows.DataObject> fill)
    {
        var data = new System.Windows.DataObject();
        fill(data);
        for (int attempt = 0; ; attempt++)
        {
            try { Clipboard.SetDataObject(data, true); return; }
            catch (COMException) when (attempt < 5) { await Task.Delay(50); } // pano başka programda açık
        }
    }
}
