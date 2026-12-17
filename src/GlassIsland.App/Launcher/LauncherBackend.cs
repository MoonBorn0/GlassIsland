using System;
using System.Collections.Generic;
using System.Windows.Media;
using GlassIsland.Core;

namespace GlassIsland.App.Launcher;

/// <summary>İSKELET: codex dolduracak.</summary>
public sealed class LauncherBackend : ILauncherBackend
{
    public void Refresh() { }
    public IReadOnlyList<LauncherItem> Search(string query, int max = 8) => Array.Empty<LauncherItem>();
    public IReadOnlyList<LauncherItem> Pinned(int count) => Array.Empty<LauncherItem>();
    public ImageSource? Icon(LauncherItem item) => null;
    public void Activate(LauncherItem item) { }
}
