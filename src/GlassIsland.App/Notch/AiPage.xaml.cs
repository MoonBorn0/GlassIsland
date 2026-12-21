using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using GlassIsland.Core;
using UserControl = System.Windows.Controls.UserControl;

namespace GlassIsland.App.Notch;

/// <summary>Çentik panelindeki yapay zekâ sayfası: Claude, Codex ve Gemini durumları ile kalan limitler ya da seçili dönemin kullanımı.</summary>
internal partial class AiPage : UserControl
{
    /// <summary>Durumu olan bir satıra tıklandı.</summary>
    public event Action<AiStatus>? Activated;

    public AiPage()
    {
        InitializeComponent();
        foreach (AiRow row in Rows.Children)
            row.MouseLeftButtonUp += (_, e) =>
            {
                if (row.Status is not { } status) return;
                Activated?.Invoke(status);
                e.Handled = true;
            };
    }

    public void Update(IReadOnlyList<AiStatus> statuses, IReadOnlyList<SourceLimits> limits,
        IReadOnlyList<SourceUsage> usage, UsagePeriod? period, bool lightGlass, DateTime now)
    {
        foreach (AiRow row in Rows.Children)
        {
            bool Mine(string source) => string.Equals(source, row.Source, StringComparison.OrdinalIgnoreCase);
            row.Update(statuses.FirstOrDefault(s => Mine(s.Source)), limits.FirstOrDefault(l => Mine(l.Source)), lightGlass, now);
            if (period is { } p) row.ShowUsage(usage.FirstOrDefault(u => Mine(u.Source))?.For(p) ?? PeriodUsage.Zero);
        }
    }
}
