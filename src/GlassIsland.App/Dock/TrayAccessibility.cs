using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using GlassIsland.App.Native;
using Interop.UIAutomationClient;

namespace GlassIsland.App.Dock;

// Keep COM objects on the calling MTA worker. Re-resolve the runtime ID on
// activation so a refreshed tray cannot redirect a click to a different row.
internal static class TrayAccessibility
{
    internal sealed record Item(string Name, string RuntimeId, nint Host);

    internal static List<Item> Read()
    {
        var items = new List<Item>();
        var automation = (IUIAutomation)new CUIAutomation8();
        foreach (var (host, classic) in Hosts())
        {
            try
            {
                foreach (var (item, _) in Elements(automation, host, classic))
                    items.Add(item);
            }
            catch (COMException) { /* Explorer changed while enumerating. */ }
        }
        return items;
    }

    internal static bool Activate(Item selected, bool menu)
    {
        var automation = (IUIAutomation)new CUIAutomation8();
        foreach (var (host, classic) in Hosts())
        {
            if (host != selected.Host) continue;
            foreach (var (item, element) in Elements(automation, host, classic))
            {
                if (item.RuntimeId != selected.RuntimeId) continue;
                if (menu && element is IUIAutomationElement3 target) target.ShowContextMenu();
                else if (!menu && element.GetCurrentPattern(UIA_PatternIds.UIA_InvokePatternId)
                    is IUIAutomationInvokePattern invoke) invoke.Invoke();
                else return false;
                return true;
            }
        }
        return false;
    }

    static IEnumerable<(nint Host, bool Classic)> Hosts()
    {
        var main = Win32.FindWindowEx(0, 0, "Shell_TrayWnd", null);
        if (main == 0) yield break;
        yield return (main, false);
        var overflow = Win32.FindWindowEx(0, 0, "TopLevelWindowForOverflowXamlIsland", null);
        if (overflow != 0) yield return (overflow, false);
        var tray = Win32.FindWindowEx(main, 0, "TrayNotifyWnd", null);
        var pager = tray == 0 ? 0 : Win32.FindWindowEx(tray, 0, "SysPager", null);
        var hidden = Win32.FindWindowEx(0, 0, "NotifyIconOverflowWindow", null);
        foreach (var parent in new[] { pager, hidden })
        {
            if (parent == 0) continue;
            var toolbar = Win32.FindWindowEx(parent, 0, "ToolbarWindow32", null);
            if (toolbar != 0) yield return (toolbar, true);
        }
    }

    static IEnumerable<(Item, IUIAutomationElement)> Elements(IUIAutomation automation, nint host, bool classic)
    {
        var root = automation.ElementFromHandle(host);
        if (root == null) yield break;
        var filter = classic
            ? automation.CreatePropertyCondition(UIA_PropertyIds.UIA_ControlTypePropertyId, UIA_ControlTypeIds.UIA_ButtonControlTypeId)
            : automation.CreatePropertyCondition(UIA_PropertyIds.UIA_AutomationIdPropertyId, "NotifyItemIcon");
        var elements = root.FindAll(TreeScope.TreeScope_Descendants, filter);
        for (int i = 0; i < elements.Length; i++)
        {
            var element = elements.GetElement(i);
            string name = element.CurrentName?.Trim() ?? "";
            if (name.Length == 0 || element.GetRuntimeId() is not int[] id || id.Length == 0) continue;
            yield return (new Item(name, string.Join(".", id), host), element);
        }
    }
}
