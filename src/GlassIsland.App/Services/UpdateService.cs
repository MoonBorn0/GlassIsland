using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using GlassIsland.Core;

namespace GlassIsland.App.Services;

/// <summary>Günde bir kez GitHub'da yeni sürüm var mı diye bakar. Yayın yoksa ya da bağlantı kurulamazsa sessiz kalır.</summary>
internal sealed class UpdateService(IslandWindow window, AppSettings settings) : IDisposable
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    Timer? _timer;

    /// <summary>Bulunan yeni sürüm; bildirim alanı menüsünde de görünür.</summary>
    internal static AppUpdate? Available { get; private set; }

    // İlk bakış açılıştan bir dakika sonra: Windows açılırken ağ henüz hazır olmayabilir.
    public void Start() => _timer = new Timer(_ => _ = CheckAsync(), null, TimeSpan.FromMinutes(1), TimeSpan.FromHours(24));

    async Task CheckAsync()
    {
        if (!settings.CheckUpdates) return;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, UpdateCheck.Latest);
            request.Headers.UserAgent.ParseAdd("GlassIsland"); // GitHub boş kullanıcı aracısını reddeder
            using var response = await Http.SendAsync(request);
            if (!response.IsSuccessStatusCode) return; // yayın yoksa 404
            var current = typeof(UpdateService).Assembly.GetName().Version ?? new Version();
            if (UpdateCheck.Newer(await response.Content.ReadAsStringAsync(), current) is not { } update) return;
            Available = update;
            _ = window.Dispatcher.BeginInvoke(() =>
            {
                // Her sürüm adada bir kez haber verilir.
                if (settings.NotifiedVersion == update.Version || !window.Machine.ShowUpdate(update, DateTime.UtcNow)) return;
                settings.NotifiedVersion = update.Version;
                try { settings.Save(AppSettings.DefaultPath); }
                catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { }
                window.Refresh();
            });
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { }
    }

    internal static void Open(AppUpdate update)
    {
        try { Process.Start(new ProcessStartInfo(update.Url) { UseShellExecute = true })?.Dispose(); }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException) { }
    }

    public void Dispose() => _timer?.Dispose();
}
