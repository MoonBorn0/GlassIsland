using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using GlassIsland.App.Dock;
using GlassIsland.App.Native;
using GlassIsland.Core;

namespace GlassIsland.App.Services;

/// <summary>Açık pencereleri düzen olarak kaydeder; düzen seçilince uygulamaları açıp kaydedildikleri yere koyar.</summary>
internal sealed class WorkspaceService
{
    static readonly TimeSpan WindowTimeout = TimeSpan.FromSeconds(25);
    bool _opening;

    public WorkspaceList List { get; } = new(WorkspaceList.DefaultPath);

    /// <summary>Şu an ekranda duran (simge durumunda olmayan) pencereler, en öndeki önce.</summary>
    public static IReadOnlyList<WorkspaceWindow> Current()
    {
        var order = new List<nint>();
        Win32.EnumWindows((hwnd, _) => { order.Add(hwnd); return true; }, 0);
        return DockInventory.Scan([], [])
            .Where(g => !g.App.Id.StartsWith("pid:", StringComparison.Ordinal))
            .SelectMany(g => g.Windows.Select(hwnd => (g.App, hwnd)))
            .OrderBy(w => order.IndexOf(w.hwnd))
            .Select(w => Describe(w.App, w.hwnd)).OfType<WorkspaceWindow>().ToArray();
    }

    /// <summary>Şu anki pencereleri bu adla kaydeder; kaydedilen pencere sayısı, kaydedilemediyse 0.</summary>
    public int SaveCurrent(string name)
    {
        var windows = Current();
        return List.Save(name, windows) ? windows.Count : 0;
    }

    static WorkspaceWindow? Describe(DockApp app, nint hwnd)
    {
        var placement = new Placement { Length = Marshal.SizeOf<Placement>() };
        if (Win32.IsIconic(hwnd) || !GetWindowPlacement(hwnd, ref placement)) return null;
        bool maximized = Win32.IsZoomed(hwnd);
        var screen = Screen.FromHandle(hwnd);
        var work = screen.WorkingArea;
        Win32.RECT r;
        // Büyütülmüş pencerenin küçültüldüğünde döneceği yer; bu değer çalışma alanına göre verilir.
        if (maximized)
        {
            r = placement.Normal;
            (r.Left, r.Right) = (r.Left + work.Left - screen.Bounds.Left, r.Right + work.Left - screen.Bounds.Left);
            (r.Top, r.Bottom) = (r.Top + work.Top - screen.Bounds.Top, r.Bottom + work.Top - screen.Bounds.Top);
        }
        else if (!Win32.GetWindowRect(hwnd, out r)) return null;
        return new(app.Name, app.AppId, app.Exe, screen.DeviceName,
            (double)(r.Left - work.Left) / work.Width, (double)(r.Top - work.Top) / work.Height,
            (double)(r.Right - r.Left) / work.Width, (double)(r.Bottom - r.Top) / work.Height, maximized);
    }

    /// <summary>Açık olanları yerleştirir, olmayanları açar. Önceki düzen hâlâ açılıyorsa yok sayılır.</summary>
    public async Task OpenAsync(Workspace workspace)
    {
        if (_opening) return;
        _opening = true;
        try
        {
            await Task.Run(async () =>
            {
                var groups = workspace.Windows.GroupBy(w => App(w).Id, StringComparer.OrdinalIgnoreCase);
                var used = await Task.WhenAll(groups.Select(g => OpenAppAsync(App(g.First()), g.ToArray())));
                var placed = used.SelectMany(u => u).ToDictionary(p => p.Window, p => p.Handle, ReferenceEqualityComparer.Instance as IEqualityComparer<WorkspaceWindow>);
                // Arkadan öne: kaydedildiğindeki üst üste binme sırası korunur, en öndeki odaklanır.
                foreach (var window in workspace.Windows.Reverse())
                    if (placed.TryGetValue(window, out var hwnd)) Raise(hwnd);
                if (workspace.Windows.FirstOrDefault(placed.ContainsKey) is { } first) Win32.FocusWindow(placed[first]);
            });
        }
        finally { _opening = false; }
    }

    static DockApp App(WorkspaceWindow window) => new(window.Name, window.AppId, window.Exe);

    static async Task<List<(WorkspaceWindow Window, nint Handle)>> OpenAppAsync(DockApp app, WorkspaceWindow[] windows)
    {
        var result = new List<(WorkspaceWindow, nint)>();
        var taken = new HashSet<nint>();
        foreach (var window in windows)
        {
            nint hwnd = Free();
            bool started = hwnd == 0;
            if (started) DockBackend.StartApp(app);
            var until = DateTime.UtcNow + WindowTimeout;
            while (true)
            {
                while (hwnd == 0 && DateTime.UtcNow < until)
                {
                    await Task.Delay(400);
                    hwnd = Free();
                }
                if (hwnd == 0) return result; // açılmadı ya da ikinci pencereye izin vermiyor
                Put(hwnd, window);
                if (!started) break;
                // Yeni açılan uygulama kendi eski yerine dönebilir ya da bu yalnızca açılış ekranı olabilir.
                await Task.Delay(1500);
                if (Win32.IsWindow(hwnd) && Win32.IsWindowVisible(hwnd)) { Put(hwnd, window); break; }
                hwnd = 0;
            }
            taken.Add(hwnd);
            result.Add((window, hwnd));
        }
        return result;

        nint Free() => DockInventory.Scan([app], []).First(g => g.App.Id == app.Id).Windows.FirstOrDefault(h => !taken.Contains(h));
    }

    static void Put(nint hwnd, WorkspaceWindow window)
    {
        var screen = Screen.AllScreens.FirstOrDefault(s => s.DeviceName == window.Screen) ?? Screen.PrimaryScreen!;
        var work = screen.WorkingArea;
        var (x, y, width, height) = window.Place((work.Left, work.Top, work.Width, work.Height));
        if (Win32.IsIconic(hwnd) || Win32.IsZoomed(hwnd)) Win32.ShowWindow(hwnd, Win32.SW_RESTORE);
        // Başka ölçekli ekrana geçerken uygulama kendini yeniden boyutlandırır; ikinci çağrı boyutu kesinleştirir.
        for (int i = 0; i < 2; i++) Win32.SetWindowPos(hwnd, 0, x, y, width, height, 0x4014 /* ASYNC | NOZORDER | NOACTIVATE */);
        if (window.Maximized) Win32.ShowWindow(hwnd, 3 /* SW_MAXIMIZE */);
    }

    static void Raise(nint hwnd) => Win32.SetWindowPos(hwnd, 0, 0, 0, 0, 0, 0x4013 /* ASYNC | NOSIZE | NOMOVE | NOACTIVATE */);

    [StructLayout(LayoutKind.Sequential)]
    struct Placement
    {
        public int Length, Flags, Show;
        public System.Drawing.Point Min, Max;
        public Win32.RECT Normal;
    }

    [DllImport("user32.dll")] static extern bool GetWindowPlacement(nint hwnd, ref Placement placement);
}
