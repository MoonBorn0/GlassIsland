using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GlassIsland.Core;
using QRCoder;
using UserControl = System.Windows.Controls.UserControl;

namespace GlassIsland.App.Notch;

internal partial class PhoneDropView : UserControl
{
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    PhoneDrop? _drop;
    int _count;
    string? _lastFile;

    public event Action<string>? FileReceived;
    public event Action? Closed;

    public PhoneDropView()
    {
        InitializeComponent();
        Lang.Changed += () => Update(DateTimeOffset.UtcNow);
        _timer.Tick += (_, _) => Update(DateTimeOffset.UtcNow);
    }

    public void Begin()
    {
        if (_drop?.Running == true) return;
        End();
        try
        {
            if (PhoneDrop.FindLanAddress() is { } address)
            {
                Begin(new PhoneDrop(Downloads(), address));
                return;
            }
        }
        catch (Exception) { End(); }
        ErrorPanel.Visibility = Visibility.Visible;
    }

    internal void Begin(PhoneDrop drop)
    {
        _drop = drop;
        drop.Received += path => Dispatcher.InvokeAsync(() =>
        {
            if (_drop != drop) return;
            _count++;
            _lastFile = Path.GetFileName(path);
            Update(DateTimeOffset.UtcNow);
            FileReceived?.Invoke(path);
        });
        drop.Changed += () => Dispatcher.InvokeAsync(() =>
        {
            if (_drop == drop && !drop.Running) Close();
        });
        drop.Start();
        var code = DrawCode(drop.Address!.AbsoluteUri);
        Code.Source = code;
        // Her modül tam sayıda ekran pikseli olsun, yoksa kareler eşit çıkmaz.
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        Code.Width = Code.Height = code.PixelWidth * Math.Floor(116 * scale / code.PixelWidth) / scale;
        _count = 0;
        _lastFile = null;
        Transfer.Visibility = Visibility.Visible;
        Update(DateTimeOffset.UtcNow);
        _timer.Start();
    }

    public void End()
    {
        _timer.Stop();
        var drop = _drop;
        _drop = null;
        drop?.Dispose();
        Code.Source = null;
        Transfer.Visibility = ErrorPanel.Visibility = Visibility.Collapsed;
    }

    void Update(DateTimeOffset now)
    {
        if (_drop == null) return;
        int seconds = Math.Max(0, (int)Math.Ceiling((_drop.StopsAt - now).TotalSeconds));
        TimeText.Text = Lang.F("{0}:{1:00} sonra kapanır", seconds / 60, seconds % 60);
        CountText.Text = Lang.F("{0} dosya alındı", _count) + (_lastFile == null ? "" : $" · {_lastFile}");
    }

    void Close_Click(object sender, RoutedEventArgs e) => Close();

    void Close()
    {
        End();
        Closed?.Invoke();
    }

    static BitmapSource DrawCode(string text)
    {
        using var data = QRCodeGenerator.GenerateQrCode(text, QRCodeGenerator.ECCLevel.L);
        // QRCoder dört modüllük beyaz kenarı matrise ekler.
        int size = data.ModuleMatrix.Count;
        var pixels = new byte[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                pixels[y * size + x] = data.ModuleMatrix[y][x] ? (byte)0 : (byte)255;
        return BitmapSource.Create(size, size, 96, 96, PixelFormats.Gray8, null, pixels, size);
    }

    static string Downloads()
    {
        var id = new Guid("374DE290-123F-4565-9164-39C4925E467B");
        int result = SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out var path);
        try
        {
            Marshal.ThrowExceptionForHR(result);
            return Marshal.PtrToStringUni(path)!;
        }
        finally { Marshal.FreeCoTaskMem(path); }
    }

    [DllImport("shell32.dll")]
    static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);
}
