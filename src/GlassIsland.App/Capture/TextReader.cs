using System;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace GlassIsland.App.Capture;

/// <summary>Görüntüdeki yazıyı Windows'un kendi motoruyla okur; hiçbir şey dışarı gönderilmez.</summary>
internal static class TextReader
{
    /// <summary>Satırlar alt alta; yazı yoksa boş, yazı tanıma dili yüklü değilse null.</summary>
    internal static async Task<string?> ReadAsync(BitmapSource image)
    {
        var engine = OcrEngine.TryCreateFromUserProfileLanguages()
            ?? (OcrEngine.AvailableRecognizerLanguages.FirstOrDefault() is { } language ? OcrEngine.TryCreateFromLanguage(language) : null);
        if (engine == null) return null;

        // Ekran yazısı motora küçük gelir; iki katına büyütünce belirgin şekilde daha doğru okunur.
        double most = (double)OcrEngine.MaxImageDimension / Math.Max(image.PixelWidth, image.PixelHeight);
        double scale = Math.Min(image.PixelHeight < 1200 ? 2 : 1, most);
        BitmapSource scaled = scale == 1 ? image : new TransformedBitmap(image, new ScaleTransform(scale, scale));
        scaled = new FormatConvertedBitmap(scaled, PixelFormats.Pbgra32, null, 0);
        int stride = scaled.PixelWidth * 4;
        var pixels = new byte[stride * scaled.PixelHeight];
        scaled.CopyPixels(pixels, stride, 0);
        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(pixels.AsBuffer(), BitmapPixelFormat.Bgra8, scaled.PixelWidth, scaled.PixelHeight, BitmapAlphaMode.Premultiplied);
        var result = await engine.RecognizeAsync(bitmap);
        return string.Join("\r\n", result.Lines.Select(line => line.Text)).Trim();
    }
}
