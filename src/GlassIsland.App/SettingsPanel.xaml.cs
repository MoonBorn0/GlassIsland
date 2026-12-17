using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using GlassIsland.Core;

namespace GlassIsland.App;

/// <summary>Ada içinde açılan cam görünümlü hızlı ayarlar paneli.</summary>
public partial class SettingsPanel : UserControl
{
    static readonly SolidColorBrush DarkTrackBrush = Frozen(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush DarkSelectedBg = Frozen(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush DarkSelectedFg = Frozen(Color.FromRgb(0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush DarkMutedFg = Frozen(Color.FromArgb(0xA6, 0xF5, 0xF7, 0xFF));
    static readonly SolidColorBrush DarkDividerBrush = Frozen(Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush DarkToggleBorder = Frozen(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF));

    static readonly SolidColorBrush LightTrackBrush = Frozen(Color.FromArgb(0x14, 0x14, 0x16, 0x1C));
    static readonly SolidColorBrush LightSelectedBg = Frozen(Color.FromArgb(0x26, 0x14, 0x16, 0x1C));
    static readonly SolidColorBrush LightSelectedFg = Frozen(Color.FromRgb(0x14, 0x16, 0x1C));
    static readonly SolidColorBrush LightMutedFg = Frozen(Color.FromArgb(0x99, 0x14, 0x16, 0x1C));
    static readonly SolidColorBrush LightDividerBrush = Frozen(Color.FromArgb(0x1C, 0x14, 0x16, 0x1C));
    static readonly SolidColorBrush LightToggleBorder = Frozen(Color.FromArgb(0x24, 0x14, 0x16, 0x1C));

    bool _syncing;

    public event Action<RingDisplay>? RingDisplaySelected;
    public event Action<UsagePeriod>? PeriodSelected;
    public event Action<bool>? AcrylicToggled;
    public event Action<bool>? LightGlassToggled;
    public event Action? CloseRequested;

    public SettingsPanel()
    {
        InitializeComponent();
    }

    /// <summary>Ayar panelini güncel AppSettings durumuna ve cam temasına eşitler.</summary>
    public void Sync(AppSettings settings)
    {
        _syncing = true;
        try
        {
            bool light = settings.LightGlass;
            var trackBrush = light ? LightTrackBrush : DarkTrackBrush;
            var dividerBrush = light ? LightDividerBrush : DarkDividerBrush;

            RingDisplayTrack.Background = trackBrush;
            PeriodTrack.Background = trackBrush;
            Divider.Background = dividerBrush;

            StyleSegment(DisplayPercentBtn, settings.RingDisplay == RingDisplay.Percent, light);
            StyleSegment(DisplayTokensBtn, settings.RingDisplay == RingDisplay.Tokens, light);
            StyleSegment(DisplayCostBtn, settings.RingDisplay == RingDisplay.Cost, light);

            StyleSegment(PeriodTodayBtn, settings.Period == UsagePeriod.Today, light);
            StyleSegment(PeriodWeekBtn, settings.Period == UsagePeriod.Week, light);
            StyleSegment(PeriodMonthBtn, settings.Period == UsagePeriod.Month, light);

            AcrylicToggle.IsChecked = settings.Acrylic;
            StyleToggle(AcrylicToggle, settings.Acrylic, light);

            LightGlassToggle.IsChecked = settings.LightGlass;
            StyleToggle(LightGlassToggle, settings.LightGlass, light);
        }
        finally
        {
            _syncing = false;
        }
    }

    static void StyleSegment(Button btn, bool selected, bool light)
    {
        btn.Background = selected
            ? (light ? LightSelectedBg : DarkSelectedBg)
            : Brushes.Transparent;
        btn.Foreground = selected
            ? (light ? LightSelectedFg : DarkSelectedFg)
            : (light ? LightMutedFg : DarkMutedFg);
        btn.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
    }

    static void StyleToggle(ToggleButton toggle, bool isOn, bool light)
    {
        toggle.Background = isOn
            ? (light ? LightSelectedBg : DarkSelectedBg)
            : (light ? LightTrackBrush : DarkTrackBrush);
        toggle.BorderBrush = light ? LightToggleBorder : DarkToggleBorder;
        toggle.Foreground = isOn
            ? (light ? LightSelectedFg : DarkSelectedFg)
            : (light ? LightMutedFg : DarkMutedFg);
    }

    void DisplayPercent_Click(object sender, RoutedEventArgs e)
    {
        if (!_syncing) RingDisplaySelected?.Invoke(RingDisplay.Percent);
    }

    void DisplayTokens_Click(object sender, RoutedEventArgs e)
    {
        if (!_syncing) RingDisplaySelected?.Invoke(RingDisplay.Tokens);
    }

    void DisplayCost_Click(object sender, RoutedEventArgs e)
    {
        if (!_syncing) RingDisplaySelected?.Invoke(RingDisplay.Cost);
    }

    void PeriodToday_Click(object sender, RoutedEventArgs e)
    {
        if (!_syncing) PeriodSelected?.Invoke(UsagePeriod.Today);
    }

    void PeriodWeek_Click(object sender, RoutedEventArgs e)
    {
        if (!_syncing) PeriodSelected?.Invoke(UsagePeriod.Week);
    }

    void PeriodMonth_Click(object sender, RoutedEventArgs e)
    {
        if (!_syncing) PeriodSelected?.Invoke(UsagePeriod.Month);
    }

    void AcrylicToggle_Click(object sender, RoutedEventArgs e)
    {
        if (!_syncing) AcrylicToggled?.Invoke(AcrylicToggle.IsChecked == true);
    }

    void LightGlassToggle_Click(object sender, RoutedEventArgs e)
    {
        if (!_syncing) LightGlassToggled?.Invoke(LightGlassToggle.IsChecked == true);
    }

    void CloseButton_Click(object sender, RoutedEventArgs e) => CloseRequested?.Invoke();

    static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
