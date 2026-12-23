using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GlassIsland.App.Launcher;
using GlassIsland.Core;
using Brushes = System.Windows.Media.Brushes;
using FontFamily = System.Windows.Media.FontFamily;
using Image = System.Windows.Controls.Image;
using TextBox = System.Windows.Controls.TextBox;

namespace GlassIsland.App.Side;

/// <summary>Dosyanın resmi, metni ya da Windows küçük resmi; altında adı, boyutu ve düğmeler. Dosya çalıştırılmaz, HTML metin olarak görünür.</summary>
internal sealed class FilePreview : System.Windows.Controls.UserControl
{
    const int TextBytes = 64 * 1024;
    static readonly string[] Images = [".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp", ".ico", ".tif"];
    static readonly string[] Texts =
    [
        ".txt", ".md", ".log", ".csv", ".json", ".xml", ".yml", ".yaml", ".ini", ".cs", ".xaml", ".csproj", ".sln", ".js", ".ts", ".tsx", ".jsx",
        ".css", ".html", ".py", ".java", ".c", ".cpp", ".h", ".sql", ".sh", ".ps1", ".bat", ".toml",
    ];
    readonly Action _close;
    int _ticket;

    public FilePreview(Action close) => _close = close;

    /// <summary>Büyük resim bellekte kalmasın.</summary>
    public void Clear()
    {
        _ticket++;
        Content = null;
    }

    public async Task Load(string path)
    {
        int ticket = ++_ticket;
        var (picture, text, details) = await Task.Run(() => Read(path));
        if (ticket != _ticket) return;

        var bottom = new StackPanel();
        var name = SideUi.Text(Path.GetFileName(path), 15, bold: true);
        name.ToolTip = path;
        name.Margin = new Thickness(8, 12, 8, 0);
        bottom.Children.Add(name);
        bottom.Children.Add(SideUi.Hint(details));
        var buttons = new WrapPanel();
        buttons.Children.Add(SideUi.Button(Lang.T("Aç"), () => { if (Start(path)) _close(); }));
        buttons.Children.Add(SideUi.Button(Lang.T("Klasörde göster"), () => Reveal(path)));
        bottom.Children.Add(buttons);
        DockPanel.SetDock(bottom, System.Windows.Controls.Dock.Bottom);

        UIElement body;
        if (picture != null) body = new Image { Source = picture, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
        else if (text != null)
        {
            var box = new TextBox
            {
                Text = text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            };
            box.SetBinding(ForegroundProperty, new System.Windows.Data.Binding(nameof(Foreground)) { Source = this });
            body = box;
        }
        else body = SideUi.Hint(Lang.T("Bu dosyanın önizlemesi yok"));
        var card = SideUi.Card(body);
        card.Margin = new Thickness(0);
        var panel = new DockPanel();
        panel.Children.Add(bottom);
        panel.Children.Add(card);
        Content = panel;
    }

    static (BitmapSource? Picture, string? Text, string Details) Read(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (Directory.Exists(path)) return (ShellIcon.Load(path), null, Lang.T("Klasör"));
            if (!info.Exists) return (null, null, Lang.T("Bulunamadı"));
            var details = PreviewText.Size(info.Length) + " · " + info.LastWriteTime.ToString("d MMMM yyyy HH:mm", Lang.Culture);
            var extension = info.Extension.ToLowerInvariant();
            BitmapSource? picture = null;
            string? text = null;
            try
            {
                if (Images.Contains(extension)) picture = Picture(path);
                else if (Texts.Contains(extension)) text = TextOf(path);
            }
            // Bozuk ya da kilitli dosya: Windows'un küçük resmi denensin.
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or COMException or OverflowException) { }
            if (picture == null && text == null) picture = Thumbnail.Load(path) ?? ShellIcon.Load(path);
            return (picture, text, details);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return (null, null, Lang.T("Dosya okunamadı"));
        }
    }

    static FileStream OpenShared(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    static BitmapSource Picture(string path)
    {
        using var stream = OpenShared(path);
        // Küçük resim büyütülmesin, büyük resim belleği doldurmasın.
        int width = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0].PixelWidth;
        stream.Position = 0;
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        if (width > 1000) image.DecodePixelWidth = 1000;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    static string? TextOf(string path)
    {
        using var stream = OpenShared(path);
        var data = new byte[(int)Math.Min(TextBytes, stream.Length)];
        int read = stream.ReadAtLeast(data, data.Length, throwOnEndOfStream: false);
        return PreviewText.Decode(data[..read], stream.Length > read);
    }

    /// <summary>Dosyayı varsayılan uygulamasıyla açar.</summary>
    internal static bool Start(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose(); return true; }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or FileNotFoundException) { return false; }
    }

    void Reveal(string path)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\""))?.Dispose(); }
        catch (Win32Exception) { return; }
        _close();
    }

    static class Thumbnail
    {
        [StructLayout(LayoutKind.Sequential)] struct Size { public int Width, Height; }
        [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory { void GetImage(Size size, uint flags, out IntPtr bitmap); }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr context, in Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory factory);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr handle);

        internal static BitmapSource? Load(string path)
        {
            const uint BiggerSizeOk = 1, ThumbnailOnly = 8;
            try
            {
                SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItemImageFactory).GUID, out var factory);
                IntPtr bitmap = IntPtr.Zero;
                try
                {
                    factory.GetImage(new Size { Width = 512, Height = 512 }, BiggerSizeOk | ThumbnailOnly, out bitmap);
                    var source = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    source.Freeze();
                    return source;
                }
                finally
                {
                    if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
                    Marshal.ReleaseComObject(factory);
                }
            }
            // Küçük resmi olmayan dosyada Windows hata döndürür.
            catch (Exception) { return null; }
        }
    }
}
