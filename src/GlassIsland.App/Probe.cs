using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GlassIsland.Core;

namespace GlassIsland.App;

static class Probe
{
    const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic;
    static T Get<T>(object o, string n) => (T)typeof(IslandWindow).GetField(n, F)!.GetValue(o)!;
    static void Call(object o, string n) => typeof(IslandWindow).GetMethod(n, F)!.Invoke(o, new object?[] { null, null });

    public static async System.Threading.Tasks.Task Run(string dir)
    {
        Directory.CreateDirectory(dir);
        var log = new StringBuilder();
        foreach (var s in new[] { 1.0, 1.25, 1.5, 1.75 }) await One(dir, log, s);
        File.WriteAllText(Path.Combine(dir, "log.txt"), log.ToString());
    }

    static async System.Threading.Tasks.Task One(string dir, StringBuilder log, double scale)
    {
        var w = new IslandWindow(new AppSettings());
        w.Show();
        if (scale != 1) { VisualTreeHelper.SetRootDpi(w, new DpiScale(scale, scale)); w.InvalidateMeasure(); }
        log.AppendLine($"#### scale {VisualTreeHelper.GetDpi(w).DpiScaleX}");
        await System.Threading.Tasks.Task.Delay(1500);
        var root = (Canvas)w.FindName("RootCanvas");
        async System.Threading.Tasks.Task Record(string name, Action act, bool shots)
        {
            log.AppendLine($"== {name}");
            var t0 = TimeSpan.MinValue; int n = 0; var last = TimeSpan.MinValue;
            void OnFrame(object? s, EventArgs e)
            {
                var t = ((RenderingEventArgs)e).RenderingTime;
                if (t == last) return; last = t;
                if (t0 == TimeSpan.MinValue) t0 = t;
                var p = Get<FrameworkElement?>(w, "_shownPanel");
                double x = p == null || !p.IsVisible ? double.NaN : p.TransformToAncestor(root).Transform(new Point(p.ActualWidth / 2, 0)).X;
                log.AppendLine(FormattableString.Invariant($"{(t - t0).TotalMilliseconds,6:0} w={Get<double>(w, "_curW"),7:0.00} h={Get<double>(w, "_curH"),7:0.00} {p?.Name} op={p?.Opacity:0.000} cx={x * scale:0.00}"));
                if (shots && n < 14)
                {
                    var b = new RenderTargetBitmap(500, 200, 96, 96, PixelFormats.Pbgra32);
                    b.Render(root);
                    var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(b));
                    using var f = File.Create(Path.Combine(dir, $"{name}-{n:00}.png")); enc.Save(f);
                }
                n++;
            }
            act();
            CompositionTarget.Rendering += OnFrame;
            await System.Threading.Tasks.Task.Delay(900);
            CompositionTarget.Rendering -= OnFrame;
        }
        void Leave() { typeof(IslandWindow).GetField("_hovered", F)!.SetValue(w, false); w.Refresh(); }
        void Enter() => Call(w, "Island_MouseEnter");
        await Record("idle-open", Enter, false);
        await Record("close", Leave, false);
        await Record("idle-open-shots", Enter, scale == 1);
        await Record("close2", Leave, false);
        w.Machine.SetMedia(new MediaInfo("Deneme parca", "Sanatci", true)); 
        await Record("media-peek", w.Refresh, false);
        await Record("media-open", Enter, false);
        await Record("media-close", Leave, false);
        w.Close();
    }
}
