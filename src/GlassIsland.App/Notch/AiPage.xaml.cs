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
        IReadOnlyList<SourceUsage> usage, UsagePeriod? period, bool lightGlass, DateTime now,
        Func<string, LimitForecast?>? forecast = null)
    {
        foreach (AiRow row in Rows.Children)
        {
            bool Mine(string source) => string.Equals(source, row.Source, StringComparison.OrdinalIgnoreCase);
            var status = statuses.FirstOrDefault(s => Mine(s.Source));
            var sourceLimits = limits.FirstOrDefault(l => Mine(l.Source));
            var estimate = period == null && (status == null || status.State == AiState.Running)
                ? forecast?.Invoke(row.Source) : null;
            var forecastText = estimate == null ? null : LimitForecaster.Text(
                estimate, estimate.RunsOutAtUtc?.ToLocalTime(), DateTime.Now);
            row.Update(status, sourceLimits, lightGlass, now, forecastText);
            if (period is { } p) row.ShowUsage(usage.FirstOrDefault(u => Mine(u.Source))?.For(p) ?? PeriodUsage.Zero);
        }
    }
}
