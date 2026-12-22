using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Text.Json;
using GlassIsland.App.Launcher;
using GlassIsland.App.Native;
using GlassIsland.Core;

namespace GlassIsland.App.Dock;

internal static class DockInventory
{
    static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
    static readonly string PinFolder = Path.Combine(Path.GetDirectoryName(AppSettings.DefaultPath)!, "Dock");
    static readonly string PinFile = Path.Combine(PinFolder, "pins.json");

    internal static DockApp[] Pins()
    {
        try
        {
            if (File.Exists(PinFile))
            {
                var saved = JsonSerializer.Deserialize<DockApp[]>(File.ReadAllText(PinFile));
                if (saved == null || saved.Any(p => p == null || string.IsNullOrWhiteSpace(p.Id)))
                    throw new JsonException();
                return saved;
            }
            Directory.CreateDirectory(PinFolder);
            var pins = new List<DockApp>();
            foreach (var app in WindowsPins())
            {
                // Keep shortcut arguments, custom icons and working directories
                // even after a user unpins the original from Windows.
                if (app.Shortcut is { } link && Path.IsPathFullyQualified(link))
                {
                    var copy = Path.Combine(PinFolder, Path.GetFileName(link));
                    try { File.Copy(link, copy, true); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                    {
                        if (CanPin(app)) pins.Add(app with { Shortcut = null });
                        continue;
                    }
                    pins.Add(app with { Shortcut = copy });
                }
                else pins.Add(app);
            }
            var result = pins.DistinctBy(p => p.Id, StringComparer.OrdinalIgnoreCase).ToArray();
            SavePins(result);
            return result;
        }
        catch (JsonException)
        {
            try
            {
                File.Copy(PinFile, PinFile + "." + Guid.NewGuid().ToString("N") + ".bak");
                SavePins([]);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>Uygulama listesi (AppsFolder) kimlikleri ve bilinen klasör kimliklerinden çözülen exe yolları.</summary>
    internal static (string Id, string? Exe)[] Catalog()
    {
        try { return AppCatalog.Scan().Select(a => (a.Id, CatalogExe(a.Id))).ToArray(); }
        catch (Exception e) when (e is COMException or InvalidCastException or ArgumentException) { return []; }
    }

    // "{bilinen klasör GUID}\Steam\steam.exe" ya da tam yol; Store kimliklerinin exe'si yok.
    static string? CatalogExe(string id)
    {
        int end = id.IndexOf('}');
        if (id.StartsWith('{') && end > 0 && Guid.TryParse(id[1..end], out var folder))
        {
            if (SHGetKnownFolderPath(ref folder, 0, 0, out var root) != 0) return null;
            try { return Path.Combine(Marshal.PtrToStringUni(root)!, id[(end + 1)..].TrimStart('\\')); }
            finally { Marshal.FreeCoTaskMem(root); }
        }
        return Path.IsPathFullyQualified(id) ? id : null;
    }

    [DllImport("shell32.dll")]
    static extern int SHGetKnownFolderPath(ref Guid id, uint flags, nint token, out nint path);

    internal static bool CanPin(DockApp app) =>
        DockModel.PackageFolder(app.AppId) != null ||
        (app.Exe != null && !app.Exe.EndsWith(@"\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase));

    internal static void SavePins(DockApp[] pins)
    {
        Directory.CreateDirectory(PinFolder);
        File.WriteAllText(PinFile + ".tmp", JsonSerializer.Serialize(pins));
        File.Move(PinFile + ".tmp", PinFile, true);
    }

    /// <summary>
    /// Windows görev çubuğundaki sabitler, görev çubuğundaki sırayla: kısayol klasöründeki .lnk dosyaları ve
    /// kısayolu olmayan Store sabitleri (Taskband\Favorites verisinde AppsFolder kimliğiyle geçenler).
    /// Veri okunamazsa kısayollar alfabetik sıralanır.
    /// </summary>
    static DockApp[] WindowsPins()
    {
        string[] links;
        try { links = Directory.GetFiles(Folder, "*.lnk"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { links = []; }
        Array.Sort(links, StringComparer.CurrentCultureIgnoreCase);

        var blob = FavoritesBlob();
        if (blob == null) return links.Select(ReadLink).ToArray();

        // Store uygulamaları: AppsFolder kimliği "Paket_yayıncı!Uygulama" biçiminde.
        var store = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var app in AppCatalog.Scan())
                if (app.Id.Contains('!')) store.TryAdd(app.Id, app.Name);
        }
        catch (Exception e) when (e is COMException or InvalidCastException or ArgumentException) { }

        var byName = links.ToDictionary(p => Path.GetFileName(p)!, p => p, StringComparer.OrdinalIgnoreCase);
        var ordered = PinOrder.Order(blob, byName.Keys.Concat(store.Keys));
        var result = new List<DockApp>();
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in ordered)
        {
            var app = byName.TryGetValue(key, out var path)
                ? ReadLink(path)
                : new DockApp(store[key], key, null, @"shell:AppsFolder\" + key);
            if (app.AppId != null && !seenIds.Add(app.AppId)) continue;
            result.Add(app);
        }
        // Veride bulunamayan kısayollar sona.
        foreach (var path in links)
            if (!ordered.Contains(Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)) result.Add(ReadLink(path));
        return result.ToArray();
    }

    static byte[]? FavoritesBlob()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Taskband");
            return key?.GetValue("Favorites") as byte[];
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return null; }
    }

    internal static DockApp ReadLink(string path)
    {
        string? exe = null, id = null;
        object? link = null;
        try
        {
            link = new ShellLink();
            ((IPersistFile)link).Load(path, 0);
            id = ReadId((IPropertyStore)link);
            var target = new StringBuilder(32768);
            if (((IShellLinkW)link).GetPath(target, target.Capacity, 0, 4 /* SLGP_RAWPATH */) == 0 && target.Length > 0)
                exe = Environment.ExpandEnvironmentVariables(target.ToString());
        }
        catch (COMException) { /* A broken shortcut can still be opened by the shell. */ }
        finally { if (link != null) Marshal.ReleaseComObject(link); }
        // Explorer's taskbar shortcut targets a shell namespace, not an exe.
        if (exe == null && id == "Microsoft.Windows.Explorer")
            exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        return new(Path.GetFileNameWithoutExtension(path), id, exe, path);
    }

    internal static DockGroup[] Scan(DockApp[] pins, string[] previous)
    {
        return DockModel.Group(pins, OpenWindow.Scan().Values.Select(w =>
        {
            var id = WindowId(w.Handle);
            var exe = w.Exe ?? ImagePath(w.ProcessId);
            var name = id != null && (exe == null || exe.EndsWith(@"\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
                ? w.Item.Name : w.Item.Detail ?? w.Item.Name;
            return (new DockApp(name, id ?? (exe == null ? $"pid:{w.ProcessId}" : null), exe), w.Handle);
        }), previous);
    }

    internal static string? ImagePath(uint pid)
    {
        var process = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (process == 0) return null;
        try
        {
            int length = 32768;
            var path = new StringBuilder(length);
            return QueryFullProcessImageName(process, 0, path, ref length) ? path.ToString() : null;
        }
        finally { CloseHandle(process); }
    }

    static string? WindowId(nint hwnd)
    {
        if (SHGetPropertyStoreForWindow(hwnd, typeof(IPropertyStore).GUID, out var store) < 0) return null;
        try { return ReadId(store); }
        finally { Marshal.ReleaseComObject(store); }
    }

    static string? ReadId(IPropertyStore store)
    {
        var key = new PropertyKey { Format = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 5 };
        if (store.GetValue(ref key, out var value) < 0) return null;
        try
        {
            var id = value.Type == 31 /* VT_LPWSTR */ ? Marshal.PtrToStringUni(value.Pointer) : null;
            return string.IsNullOrWhiteSpace(id) ? null : id;
        }
        finally { PropVariantClear(ref value); }
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    class ShellLink { }

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLinkW
    {
        [PreserveSig] int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int size, nint data, uint flags);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PropertyKey { public Guid Format; public uint Id; }

    [StructLayout(LayoutKind.Sequential)]
    struct PropVariant { public ushort Type, Reserved1, Reserved2, Reserved3; public nint Pointer, Extra; }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    }

    [DllImport("shell32.dll")]
    static extern int SHGetPropertyStoreForWindow(nint hwnd, in Guid iid, out IPropertyStore store);
    [DllImport("ole32.dll")]
    static extern int PropVariantClear(ref PropVariant value);
    [DllImport("kernel32.dll")]
    static extern nint OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern bool QueryFullProcessImageName(nint process, uint flags, StringBuilder path, ref int size);
    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(nint handle);
}
