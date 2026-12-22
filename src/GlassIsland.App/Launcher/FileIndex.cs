using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using GlassIsland.Core;

namespace GlassIsland.App.Launcher;

/// <summary>Kullanıcı klasöründeki dosyaları Windows'un kendi arama dizininden bulur; hiçbir şeyi kendisi taramaz.</summary>
internal static class FileIndex
{
    internal static readonly string Root = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    internal static Task<IReadOnlyList<LauncherItem>> SearchAsync(string query, int max) => Task.Run<IReadOnlyList<LauncherItem>>(() =>
    {
        if (FileSearch.Sql(query, Root) is not { } sql) return [];
        return FileSearch.Rank(Run(sql), query, Root, max)
            .Select(f => new LauncherItem(f.Path, System.IO.Path.GetFileName(f.Path), LauncherItemKind.File, FileSearch.Folder(f.Path, Root))).ToArray();
    });

    static List<FoundFile> Run(string sql)
    {
        var found = new List<FoundFile>();
        dynamic? connection = null, rows = null;
        try
        {
            connection = Activator.CreateInstance(Type.GetTypeFromProgID("ADODB.Connection", true)!)!;
            connection.CommandTimeout = 5;
            connection.Open("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';");
            rows = connection.Execute(sql);
            if (rows.EOF) return found;
            // Tek çağrıda bütün satırlar: [sütun, satır].
            var table = (object[,])rows.GetRows();
            for (int i = 0; i < table.GetLength(1); i++)
                if (FileSearch.PathOf(table[0, i] as string) is { } path)
                    found.Add(new(path, table[1, i] is DateTime time ? time : default, table[2, i] as string == "Directory"));
        }
        // Arama hizmeti kapalı ya da dizin hazır değil: dosya sonucu çıkmaz.
        catch (Exception e) when (e is COMException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            System.Diagnostics.Debug.WriteLine(e);
        }
        finally
        {
            foreach (object? com in new object?[] { rows, connection })
                if (com != null && Marshal.IsComObject(com)) Marshal.FinalReleaseComObject(com);
        }
        return found;
    }
}
