using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GlassIsland.Core;
using Cursors = System.Windows.Input.Cursors;
using UserControl = System.Windows.Controls.UserControl;

namespace GlassIsland.App.Notch;

/// <summary>Bir yapay zekâ aracının satırı: limit halkası, durumu ve kalan limitleri.</summary>
internal partial class AiRow : UserControl
{
    static readonly SolidColorBrush RunningBrush = Frozen(0x5B, 0xA8, 0xFF), WaitingBrush = Frozen(0xFF, 0xB5, 0x47),
        DoneBrush = Frozen(0x6E, 0xE7, 0x9C), ErrorBrush = Frozen(0xFF, 0x7A, 0x7A);

    public AiRow() => InitializeComponent();

    public string Source { get => NameText.Text; set => NameText.Text = value; }
    public AiStatus? Status { get; private set; }

    public void Update(AiStatus? status, SourceLimits? limits, bool lightGlass, DateTime now, string? forecastText = null)
    {
        Status = status;
        Cursor = status != null ? Cursors.Hand : null;
        Ring.UpdateRemainingWithIcon(Source, limits?.Primary?.RemainingPercent, lightGlass);
        Dot.Visibility = status != null ? Visibility.Visible : Visibility.Collapsed;
        if (status != null) Dot.Fill = BrushFor(status.State);
        StatusText.Text = forecastText ?? (status == null ? Lang.T("Boşta") : !string.IsNullOrWhiteSpace(status.Text) ? status.Text : status.State switch
        {
            AiState.Running => Lang.T("Çalışıyor"),
            AiState.Waiting => Lang.T("Onay bekliyor"),
            AiState.Done => Lang.T("Bitti"),
            _ => Lang.T("Hata"),
        });
        Show(limits?.FiveHour, Lang.T("5 sa"), FiveText, FiveLeft, now);
        Show(limits?.Week, Lang.T("Hafta"), WeekText, WeekLeft, now);
    }

    internal static SolidColorBrush BrushFor(AiState state) => state switch
    {
        AiState.Running => RunningBrush,
        AiState.Waiting => WaitingBrush,
        AiState.Done => DoneBrush,
        _ => ErrorBrush,
    };

    /// <summary>Limitlerin yerine dönemin token sayısını ve fiyatı biliniyorsa tahmini API maliyetini gösterir.</summary>
    public void ShowUsage(PeriodUsage usage)
    {
        FiveText.Visibility = FiveLeft.Visibility = Visibility.Visible;
        FiveText.Text = TokenFormatter.Format(usage.Tokens);
        FiveLeft.Text = Lang.T("token");
        WeekText.Visibility = WeekLeft.Visibility = usage.CostUsd != null ? Visibility.Visible : Visibility.Collapsed;
        if (usage.CostUsd is not { } cost) return;
        WeekText.Text = UsageFormatter.Cost(cost);
        WeekLeft.Text = Lang.T("tahmini");
    }

    static void Show(LimitWindow? window, string label, TextBlock percent, TextBlock left, DateTime now)
    {
        percent.Visibility = left.Visibility = window != null ? Visibility.Visible : Visibility.Collapsed;
        if (window == null) return;
        percent.Text = $"{label} {LimitFormatter.Percent(window.RemainingPercent)}";
        left.Text = LimitFormatter.Remaining(window.ResetsAtUtc, now);
    }

    static SolidColorBrush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
