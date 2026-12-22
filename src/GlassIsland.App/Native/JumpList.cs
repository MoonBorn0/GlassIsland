using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using GlassIsland.Core;

namespace GlassIsland.App.Native;

/// <summary>Atlama listesindeki bir öğe (ör. Chrome → "Yeni Gizli pencere").</summary>
public sealed record JumpTask(string Title, string Path, string Arguments, string? WorkingDirectory, bool RunAsAdmin = false)
{
    public void Start()
    {
        try
        {
            var start = new ProcessStartInfo(Path, Arguments) { UseShellExecute = true, ErrorDialog = false };
            if (RunAsAdmin) start.Verb = "runas";
            if (!string.IsNullOrEmpty(WorkingDirectory) && Directory.Exists(WorkingDirectory)) start.WorkingDirectory = WorkingDirectory;
            Process.Start(start)?.Dispose();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { Debug.WriteLine(ex); }
    }
}

/// <summary>Bir kategori: uygulamanın kendi başlığı (ör. "Son kapatılanlar") ya da "Görevler" (Title null).</summary>
public sealed record JumpCategory(string? Title, IReadOnlyList<JumpTask> Items);

/// <summary>
/// Uygulamaların özel atlama listesini (görevler ve özel kategoriler) okur:
/// %APPDATA%\Microsoft\Windows\Recent\CustomDestinations\&lt;CRC64(AppID)&gt;.customDestinations-ms.
/// </summary>
internal static class JumpList
{
    const uint Footer = 0xBABFFBAB;
    static readonly Guid ShellLinkClass = new("00021401-0000-0000-C000-000000000046");

    public static IReadOnlyList<JumpCategory> Read(string? appId, int perCategory = 6)
    {
        var result = new List<JumpCategory>();
        if (string.IsNullOrWhiteSpace(appId)) return result;
        var path = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Windows\Recent\CustomDestinations", JumpListId.FileName(appId) + ".customDestinations-ms");
        // Özel listesi olmayan uygulamada Windows "Son kullanılanlar"ı gösterir; özel listede yalnızca istenirse.
        int known = KnownRecent, knownAt = 0;
        byte[]? data = null;
        try { data = File.ReadAllBytes(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }

        if (data != null)
        {
            known = 0;
            try { Parse(data, perCategory, result, ref known, ref knownAt); }
            catch (Exception ex) { Debug.WriteLine(ex); } // Bozuk ya da bilinmeyen biçim: okunabilen kısım kalsın.
        }
        if (known is KnownRecent or KnownFrequent)
        {
            try
            {
                var items = Automatic(appId, known == KnownFrequent ? 1 : 0, perCategory);
                if (items.Count > 0)
                    result.Insert(Math.Min(knownAt, result.Count),
                        new JumpCategory(known == KnownFrequent ? "Sık kullanılanlar" : "Son kullanılanlar", items));
            }
            catch (Exception ex) { Debug.WriteLine(ex); }
        }
        return result;
    }

    const int KnownFrequent = -1, KnownRecent = -2;

    static void Parse(byte[] data, int perCategory, List<JumpCategory> result, ref int known, ref int knownAt)
    {
        int pos = 0;
        uint Uint() { var v = BitConverter.ToUInt32(data, pos); pos += 4; return v; }
        Uint(); // sürüm
        uint categories = Uint();
        Uint();
        for (uint c = 0; c < categories && pos < data.Length; c++)
        {
            uint type = Uint();
            string? title = null;
            uint count;
            if (type == 0)
            {
                int chars = BitConverter.ToUInt16(data, pos); pos += 2;
                title = Indirect(Encoding.Unicode.GetString(data, pos, chars * 2)); pos += chars * 2;
                count = Uint();
            }
            else if (type == 1) // Bilinen kategori (Sık/Son): içeriğini Windows tutar.
            {
                known = (int)Uint();
                knownAt = result.Count;
                continue;
            }
            else if (type == 2) count = Uint();
            else return;

            var items = new List<JumpTask>();
            for (uint i = 0; i < count; i++)
            {
                var kind = new Guid(new ReadOnlySpan<byte>(data, pos, 16)); pos += 16;
                if (kind != ShellLinkClass) return; // Kabuk öğesi vb.: uzunluğu bilinmez, burada dur.
                var task = ReadLink(data, ref pos);
                if (task != null && items.Count < perCategory) items.Add(task);
            }
            if (Uint() != Footer) return;
            if (items.Count > 0) result.Add(new JumpCategory(title, items));
        }
    }

    /// <summary>Windows'un uygulama için tuttuğu son/sık kullanılan öğeler (dosyalar, klasörler).</summary>
    static List<JumpTask> Automatic(string appId, int listType, int max)
    {
        var tasks = new List<JumpTask>();
        var lists = (IApplicationDocumentLists)new CApplicationDocumentLists();
        try
        {
            lists.SetAppID(appId);
            var iid = typeof(IObjectArray).GUID;
            if (lists.GetList(listType, (uint)max, ref iid, out var found) != 0 || found is not IObjectArray array) return tasks;
            try
            {
                array.GetCount(out uint count);
                var unknown = new Guid("00000000-0000-0000-C000-000000000046");
                for (uint i = 0; i < count && tasks.Count < max; i++)
                {
                    array.GetAt(i, ref unknown, out var entry);
                    try
                    {
                        if (entry is IShellLinkW link)
                        {
                            var text = new StringBuilder(1024);
                            link.GetPath(text, text.Capacity, IntPtr.Zero, 0);
                            string target = text.ToString();
                            text.Clear(); link.GetArguments(text, text.Capacity);
                            string args = text.ToString();
                            var title = Title(link) ?? System.IO.Path.GetFileNameWithoutExtension(target);
                            if (target.Length > 0 && !string.IsNullOrWhiteSpace(title)) tasks.Add(new JumpTask(title, target, args, null));
                        }
                        else if (entry is IShellItem item)
                        {
                            item.GetDisplayName(0x80058000 /* SIGDN_FILESYSPATH */, out var file);
                            item.GetDisplayName(0 /* SIGDN_NORMALDISPLAY */, out var name);
                            if (!string.IsNullOrEmpty(file) && !string.IsNullOrWhiteSpace(name)) tasks.Add(new JumpTask(name!, file!, "", null));
                        }
                    }
                    catch (Exception ex) when (ex is COMException or ArgumentException) { } // Silinmiş dosya vb.
                    finally { if (entry != null) Marshal.ReleaseComObject(entry); }
                }
            }
            finally { Marshal.ReleaseComObject(array); }
        }
        finally { Marshal.ReleaseComObject(lists); }
        return tasks;
    }

    static JumpTask? ReadLink(byte[] data, ref int pos)
    {
        bool admin = ShellLinkHeader.RunsAsAdmin(data, pos);
        var stream = SHCreateMemStream(data, (uint)data.Length) ?? throw new InvalidDataException();
        try
        {
            stream.Seek(pos, 0, IntPtr.Zero);
            var link = (IShellLinkW)new CShellLink();
            try
            {
                ((IPersistStream)link).Load(stream);
                var position = Marshal.AllocHGlobal(8);
                try
                {
                    stream.Seek(0, 1 /* STREAM_SEEK_CUR */, position);
                    pos = (int)Marshal.ReadInt64(position);
                }
                finally { Marshal.FreeHGlobal(position); }

                var text = new StringBuilder(1024);
                link.GetPath(text, text.Capacity, IntPtr.Zero, 0);
                string target = text.ToString();
                text.Clear(); link.GetArguments(text, text.Capacity);
                string args = text.ToString();
                text.Clear(); link.GetWorkingDirectory(text, text.Capacity);
                string dir = text.ToString();
                string? title = Title(link);
                if (string.IsNullOrWhiteSpace(target) || string.IsNullOrWhiteSpace(title)) return null;
                return new JumpTask(title!, target, args, dir, admin);
            }
            finally { Marshal.ReleaseComObject(link); }
        }
        finally { Marshal.ReleaseComObject(stream); }
    }

    static string? Title(IShellLinkW link)
    {
        if (link is not IPropertyStore store) return null;
        var key = new PropertyKey(new Guid("F29F85E0-4FF9-1068-AB91-08002B27B3D9"), 2); // System.Title
        var value = new PropVariant();
        try
        {
            if (store.GetValue(ref key, ref value) != 0 || value.vt != 31 /* VT_LPWSTR */) return null;
            return Indirect(Marshal.PtrToStringUni(value.pointer));
        }
        finally { PropVariantClear(ref value); }
    }

    /// <summary>"@dosya.dll,-123" biçimindeki dolaylı metni çözer.</summary>
    static string? Indirect(string? text)
    {
        if (string.IsNullOrEmpty(text) || text[0] != '@') return text;
        var buffer = new StringBuilder(512);
        return SHLoadIndirectString(text, buffer, buffer.Capacity, IntPtr.Zero) == 0 ? buffer.ToString() : null;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PropertyKey { public Guid fmtid; public uint pid; public PropertyKey(Guid f, uint p) { fmtid = f; pid = p; } }

    [StructLayout(LayoutKind.Sequential)]
    struct PropVariant { public ushort vt; ushort r1, r2, r3; public IntPtr pointer; IntPtr extra; }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class CShellLink { }
    [ComImport, Guid("86BEC222-30F2-47E0-9F25-60D11CD75C28")] class CApplicationDocumentLists { }

    [ComImport, Guid("3C594F9F-9F30-47A1-979A-C9E83D3D0A06"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IApplicationDocumentLists
    {
        void SetAppID([MarshalAs(UnmanagedType.LPWStr)] string appId);
        [PreserveSig] int GetList(int listType, uint itemsDesired, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object? list);
    }

    [ComImport, Guid("92CA9DCD-5622-4BBA-A805-5E9F541BD8C9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IObjectArray
    {
        void GetCount(out uint count);
        void GetAt(uint index, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object? item);
    }

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem
    {
        void BindToHandler(IntPtr bc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
        void GetParent(out IShellItem parent);
        void GetDisplayName(uint sigdn, [MarshalAs(UnmanagedType.LPWStr)] out string? name);
    }

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int cch, IntPtr findData, uint flags);
        void GetIDList(out IntPtr pidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int cch);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int cch);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int cch);
    }

    [ComImport, Guid("00000109-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPersistStream
    {
        void GetClassID(out Guid clsid);
        [PreserveSig] int IsDirty();
        void Load(IStream stream);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, ref PropVariant value);
    }

    [DllImport("shlwapi.dll", EntryPoint = "#12")]
    static extern IStream? SHCreateMemStream(byte[] data, uint size);

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    static extern int SHLoadIndirectString(string source, StringBuilder buffer, int size, IntPtr reserved);

    [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant value);
}
