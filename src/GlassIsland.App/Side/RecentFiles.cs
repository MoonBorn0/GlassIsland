using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace GlassIsland.App.Side;

/// <summary>Windows'un "son kullanılanlar" kısayollarından son açılan dosyalar.</summary>
internal static class RecentFiles
{
    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder file, int max, IntPtr findData, uint flags);
        void GetIDList(out IntPtr idList);
        void SetIDList(IntPtr idList);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder name, int max);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder dir, int max);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder args, int max);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int show);
        void SetShowCmd(int show);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder icon, int max, out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string icon, int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
        void Resolve(IntPtr window, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
    }
    [ComImport, Guid("0000010B-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPersistFile
    {
        void GetClassID(out Guid id);
        [PreserveSig] int IsDirty();
        void Load([MarshalAs(UnmanagedType.LPWStr)] string file, uint mode);
        void Save([MarshalAs(UnmanagedType.LPWStr)] string file, bool remember);
        void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string file);
        void GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string file);
    }
    [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }

    /// <summary>En yeni önce, var olan dosyalar. Ağ yolları atlanır: yanıt vermeyen sunucu listeyi bekletmesin.</summary>
    public static IReadOnlyList<string> Load(int max)
    {
        IReadOnlyList<string> result = [];
        var thread = new Thread(() => result = Read(max)) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return result;
    }

    static List<string> Read(int max)
    {
        var found = new List<string>();
        FileInfo[] links;
        try { links = new DirectoryInfo(Environment.GetFolderPath(Environment.SpecialFolder.Recent)).GetFiles("*.lnk"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return found; }
        var drives = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        // Klasör kısayolları da burada; dosyalar yetsin diye biraz fazlasına bakılır.
        foreach (var link in links.OrderByDescending(l => l.LastWriteTimeUtc).Take(max * 4))
        {
            if (found.Count == max) break;
            if (Target(link.FullName) is not { Length: > 0 } path || path.StartsWith(@"\\") || Path.GetPathRoot(path) is not { Length: > 0 } root) continue;
            if (!drives.TryGetValue(root, out bool local)) drives[root] = local = IsLocal(root);
            if (local && File.Exists(path) && !found.Contains(path, StringComparer.OrdinalIgnoreCase)) found.Add(path);
        }
        return found;
    }

    // Resolve çağrılmaz: taşınan dosyayı diskte arayabilir.
    static string? Target(string link)
    {
        const uint RawPath = 4;
        object? shell = null;
        try
        {
            shell = new ShellLink();
            ((IPersistFile)shell).Load(link, 0);
            var path = new System.Text.StringBuilder(1024);
            ((IShellLinkW)shell).GetPath(path, path.Capacity, IntPtr.Zero, RawPath);
            return Environment.ExpandEnvironmentVariables(path.ToString());
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or InvalidCastException) { return null; }
        finally { if (shell != null) Marshal.ReleaseComObject(shell); }
    }

    static bool IsLocal(string root)
    {
        try { return new DriveInfo(root) is { DriveType: not DriveType.Network, IsReady: true }; }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { return false; }
    }
}
