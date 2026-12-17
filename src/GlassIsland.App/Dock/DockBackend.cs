using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace GlassIsland.App.Dock;

/// <summary>İSKELET: codex dolduracak.</summary>
public sealed class DockBackend : IDockBackend, IDisposable
{
    public event Action? Changed { add { } remove { } }
    public IReadOnlyList<DockItem> Items() => Array.Empty<DockItem>();
    public ImageSource? Icon(DockItem item) => null;
    public void Click(DockItem item) { }
    public void Launch(DockItem item) { }
    public void Close(DockItem item) { }
    public void OpenStart() { }
    public void OpenSearch() { }
    public void OpenTray() { }
    public void OpenQuickSettings() { }
    public void OpenNotifications() { }
    public DockStatus Status() => new(0, false, true, false, null, false);
    public void Dispose() { }
}
