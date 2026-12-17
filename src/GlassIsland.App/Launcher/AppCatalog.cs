using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using GlassIsland.Core;

namespace GlassIsland.App.Launcher;

internal static class AppCatalog
{
    public static LauncherItem[] Scan()
    {
        var apps = new Dictionary<string, LauncherItem>(StringComparer.OrdinalIgnoreCase);
        dynamic? shell = null, folder = null, items = null;
        try
        {
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", true)!)!;
            folder = shell.NameSpace("shell:AppsFolder");
            items = folder.Items();
            int count = items.Count;
            for (int i = 0; i < count; i++)
            {
                dynamic? item = null;
                try
                {
                    item = items.Item(i);
                    if (item == null) continue;
                    string name = item.Name;
                    string id = item.Path;
                    if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name) ||
                        name.Contains("uninstall", StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("kaldır", StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("kaldir", StringComparison.OrdinalIgnoreCase)) continue;
                    apps.TryAdd(id, new LauncherItem(id, name, LauncherItemKind.App));
                }
                catch (COMException) { /* Kısayol tarama sırasında kaldırılmış olabilir. */ }
                finally { Release(item); }
            }
            return new List<LauncherItem>(apps.Values).ToArray();
        }
        finally
        {
            Release(items);
            Release(folder);
            Release(shell);
        }
    }

    static void Release(object? value)
    {
        if (value != null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
    }
}
