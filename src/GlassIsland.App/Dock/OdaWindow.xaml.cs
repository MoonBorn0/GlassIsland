using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using GlassIsland.App.Native;
using GlassIsland.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace GlassIsland.App.Dock;

internal partial class OdaWindow : Window
{
    const int GwlExstyle = -20;
    const int WsExToolWindow = 0x00000080;
    const int DwmwaWindowCornerPreference = 33;
    const int DwmwcpRound = 2;
    readonly Uri _site;
    readonly string _dataFolder;
    readonly DispatcherTimer _idleTimer = new() { Interval = TimeSpan.FromMinutes(5) };
    bool _voice;
    bool _shuttingDown;
    bool _runtimeFailure;
    bool _initializing;
    string _messageKey = "Oda açılıyor…";
    bool _showRetry;
    IntPtr _hwnd;
    WebView2? _browser;
    CoreWebView2? BrowserCore => _browser?.CoreWebView2;

    internal new event Action<OdaState>? StateChanged;

    internal OdaWindow(Uri site, string dataFolder)
    {
        _site = site;
        _dataFolder = dataFolder;
        InitializeComponent();
        ApplyLanguage();
        _idleTimer.Tick += IdleTimer_Tick;
        SourceInitialized += OnSourceInitialized;
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) _idleTimer.Stop();
            else UpdateIdleTimer();
        };
    }

    internal void Toggle(FrameworkElement anchor)
    {
        if (_shuttingDown) return;
        if (IsVisible)
        {
            if (GetForegroundWindow() == _hwnd) Hide();
            else Activate();
            return;
        }
        PlaceNear(anchor);
        Show();
        Activate();
        _idleTimer.Stop();
        if (BrowserCore is null) _ = InitializeBrowserAsync();
    }

    internal void ApplyLanguage()
    {
        RetryButton.Content = Lang.T("Tekrar dene");
        MessageText.Text = Lang.T(_messageKey);
        RetryButton.Visibility = _showRetry ? Visibility.Visible : Visibility.Collapsed;
    }

    internal void ShutdownWindow()
    {
        _shuttingDown = true;
        _idleTimer.Stop();
        DisposeBrowser();
        Close();
    }

    void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        int style = GetWindowLong(_hwnd, GwlExstyle);
        SetWindowLong(_hwnd, GwlExstyle, style | WsExToolWindow);
        int preference = DwmwcpRound;
        _ = DwmSetWindowAttribute(_hwnd, DwmwaWindowCornerPreference, ref preference, sizeof(int));
    }

    void PlaceNear(FrameworkElement anchor)
    {
        anchor.UpdateLayout();
        var source = PresentationSource.FromVisual(anchor);
        double sx = source?.CompositionTarget?.TransformToDevice.M11 ?? 1;
        double sy = source?.CompositionTarget?.TransformToDevice.M22 ?? 1;
        var point = anchor.PointToScreen(new Point(anchor.ActualWidth / 2, 0));
        var monitor = MonitorFromPoint(new POINT { X = (int)point.X, Y = (int)point.Y }, 2);
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return;
        // Piksel ile yerleştirilir: WPF'in Left/Top'u, DPI'ı farklı ikinci ekranda yanlış yere düşer.
        int width = Math.Min((int)(400 * sx), info.rcWork.Right - info.rcWork.Left);
        int height = Math.Min((int)(640 * sy), info.rcWork.Bottom - info.rcWork.Top);
        int left = Math.Clamp((int)point.X - width / 2, info.rcWork.Left, info.rcWork.Right - width);
        int top = Math.Clamp((int)(point.Y - 8 * sy) - height, info.rcWork.Top, info.rcWork.Bottom - height);
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        // İlk taşıma başka DPI'lı ekrana geçirip boyu değiştirebilir; ikincisi kesinleştirir.
        for (int i = 0; i < 2; i++) Win32.SetWindowPos(hwnd, 0, left, top, width, height, 0x14 /* NOZORDER | NOACTIVATE */);
    }

    async System.Threading.Tasks.Task InitializeBrowserAsync()
    {
        if (_initializing || _shuttingDown || !IsVisible) return;
        _initializing = true;
        _runtimeFailure = false;
        ShowMessage("Oda açılıyor…", false);
        try
        {
            Directory.CreateDirectory(_dataFolder);
            if (_browser is null)
            {
                _browser = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(0x0E, 0x0F, 0x14) };
                BrowserHost.Children.Add(_browser);
            }
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: _dataFolder);
            if (_shuttingDown) return;
            await _browser.EnsureCoreWebView2Async(environment);
            ConfigureBrowser();
            ShowPage();
            BrowserCore!.Navigate(_site.AbsoluteUri);
        }
        catch
        {
            if (!_shuttingDown)
            {
                _runtimeFailure = true;
                ShowMessage("Oda açılamadı. Microsoft Edge WebView2 gerekiyor.", true);
            }
        }
        finally
        {
            _initializing = false;
            UpdateIdleTimer(); // açılırken gizlendiyse
        }
    }

    void ConfigureBrowser()
    {
        var core = BrowserCore!;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsPasswordAutosaveEnabled = false;
        core.Settings.IsGeneralAutofillEnabled = false;
        core.NavigationStarting += Browser_NavigationStarting;
        core.NavigationCompleted += Browser_NavigationCompleted;
        core.NewWindowRequested += Browser_NewWindowRequested;
        core.PermissionRequested += Browser_PermissionRequested;
        core.WebMessageReceived += Browser_WebMessageReceived;
        core.ProcessFailed += Browser_ProcessFailed;
    }

    void Browser_NavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (OdaLink.SameOrigin(e.Uri, _site)) return;
        e.Cancel = true;
        OpenOutside(e.Uri);
    }

    void Browser_NavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        // Dış bağlantı tarayıcıda açılırken buradaki gezinme iptal edilir; bu bir bağlantı hatası değildir.
        if (e.IsSuccess || e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled) return;
        ShowMessage("Oda'ya bağlanılamadı.", true);
    }

    void Browser_NewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        if (OdaLink.OpensOutside(e.Uri, _site)) OpenOutside(e.Uri);
    }

    void Browser_PermissionRequested(object? sender, CoreWebView2PermissionRequestedEventArgs e)
    {
        e.State = e.PermissionKind == CoreWebView2PermissionKind.Microphone
            && OdaLink.SameOrigin(e.Uri, _site)
            ? CoreWebView2PermissionState.Allow
            : CoreWebView2PermissionState.Deny;
    }

    void Browser_WebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!OdaLink.SameOrigin(e.Source, _site)) return;
        try
        {
            var state = OdaLink.Parse(e.WebMessageAsJson);
            if (state is null) return;
            _voice = state.Voice;
            StateChanged?.Invoke(state);
            UpdateIdleTimer();
        }
        catch { }
    }

    void Browser_ProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        // GPU ya da yardımcı süreçler kendiliğinden yenilenir; yalnızca sayfanın kendisi gittiyse kapat.
        if (e.ProcessFailedKind is not (CoreWebView2ProcessFailedKind.BrowserProcessExited
            or CoreWebView2ProcessFailedKind.RenderProcessExited)) return;
        Dispatcher.BeginInvoke(PageLost);
    }

    void PageLost()
    {
        if (_shuttingDown) return;
        DisposeBrowser();
        if (_voice)
        {
            _voice = false;
            StateChanged?.Invoke(new OdaState(false, 0));
        }
        ShowMessage("Oda'ya bağlanılamadı.", true);
    }

    void OpenOutside(string url)
    {
        if (!OdaLink.OpensOutside(url, _site)) return;
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { }
    }

    void ShowMessage(string key, bool retry)
    {
        _messageKey = key;
        _showRetry = retry;
        MessageText.Text = Lang.T(key);
        RetryButton.Visibility = retry ? Visibility.Visible : Visibility.Collapsed;
        MessagePanel.Visibility = Visibility.Visible;
        BrowserHost.Visibility = Visibility.Collapsed;
    }

    void ShowPage()
    {
        MessagePanel.Visibility = Visibility.Collapsed;
        BrowserHost.Visibility = Visibility.Visible;
    }

    async void RetryButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_runtimeFailure || BrowserCore is null)
            {
                DisposeBrowser();
                await InitializeBrowserAsync();
            }
            else
            {
                ShowMessage("Oda açılıyor…", false);
                ShowPage();
                BrowserCore!.Navigate(_site.AbsoluteUri);
            }
        }
        catch
        {
            ShowMessage(_runtimeFailure
                ? "Oda açılamadı. Microsoft Edge WebView2 gerekiyor."
                : "Oda'ya bağlanılamadı.", true);
        }
    }

    void UpdateIdleTimer()
    {
        if (IsVisible || _voice || BrowserCore is null || _shuttingDown)
        {
            _idleTimer.Stop();
            return;
        }
        _idleTimer.Stop();
        _idleTimer.Start();
    }

    void IdleTimer_Tick(object? sender, EventArgs e)
    {
        _idleTimer.Stop();
        if (!IsVisible && !_voice) DisposeBrowser();
    }

    void DisposeBrowser()
    {
        _idleTimer.Stop();
        try
        {
            if (BrowserCore is { } core)
            {
                core.NavigationStarting -= Browser_NavigationStarting;
                core.NavigationCompleted -= Browser_NavigationCompleted;
                core.NewWindowRequested -= Browser_NewWindowRequested;
                core.PermissionRequested -= Browser_PermissionRequested;
                core.WebMessageReceived -= Browser_WebMessageReceived;
                core.ProcessFailed -= Browser_ProcessFailed;
            }
            _browser?.Dispose();
        }
        catch { }
        _browser = null;
        BrowserHost.Children.Clear();
        BrowserHost.Visibility = Visibility.Collapsed;
    }

    void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { }
        }
    }

    void CloseButton_Click(object sender, RoutedEventArgs e) => Hide();

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_shuttingDown)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT point, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Auto)] static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
