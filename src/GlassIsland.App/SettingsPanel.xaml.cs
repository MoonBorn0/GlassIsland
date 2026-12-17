using System;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using GlassIsland.Core;

namespace GlassIsland.App;

/// <summary>Kenar çubuğundan sola açılan iki sekmeli ("Çubuk" / "Token maliyetleri") ayarlar paneli.</summary>
public partial class SettingsPanel : UserControl
{
    static readonly SolidColorBrush DangerBrush = Frozen(Color.FromRgb(0xFF, 0x7A, 0x7A));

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
    bool _lightGlass;
    int _activeTab;
    string? _lastCostSignature;

    public event Action<RingDisplay>? RingDisplaySelected;
    public event Action<UsagePeriod>? PeriodSelected;
    public event Action<bool>? SidebarPinnedToggled;
    public event Action<bool>? AcrylicToggled;
    public event Action<bool>? LightGlassToggled;
    public event Action? CloseRequested;

    public SettingsPanel()
    {
        InitializeComponent();
        ApplyTabState();
    }

    /// <summary>Ayar panelini güncel AppSettings durumuna ve cam temasına eşitler.</summary>
    public void Sync(AppSettings settings)
    {
        _syncing = true;
        try
        {
            _lightGlass = settings.LightGlass;
            bool light = _lightGlass;
            var trackBrush = light ? LightTrackBrush : DarkTrackBrush;
            var dividerBrush = light ? LightDividerBrush : DarkDividerBrush;

            TabTrack.Background = trackBrush;
            RingDisplayTrack.Background = trackBrush;
            PeriodTrack.Background = trackBrush;
            CostsPeriodTrack.Background = trackBrush;
            Divider.Background = dividerBrush;
            CostsHeaderDivider.Background = dividerBrush;
            CostsTotalDivider.Background = dividerBrush;

            ApplyTabState();

            StyleSegment(DisplayPercentBtn, settings.RingDisplay == RingDisplay.Percent, light);
            StyleSegment(DisplayTokensBtn, settings.RingDisplay == RingDisplay.Tokens, light);
            StyleSegment(DisplayCostBtn, settings.RingDisplay == RingDisplay.Cost, light);

            StyleSegment(PeriodTodayBtn, settings.Period == UsagePeriod.Today, light);
            StyleSegment(PeriodWeekBtn, settings.Period == UsagePeriod.Week, light);
            StyleSegment(PeriodMonthBtn, settings.Period == UsagePeriod.Month, light);

            StyleSegment(CostsPeriodTodayBtn, settings.Period == UsagePeriod.Today, light);
            StyleSegment(CostsPeriodWeekBtn, settings.Period == UsagePeriod.Week, light);
            StyleSegment(CostsPeriodMonthBtn, settings.Period == UsagePeriod.Month, light);

            PinnedToggle.IsChecked = settings.SidebarPinned;
            StyleToggle(PinnedToggle, settings.SidebarPinned, light);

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

    /// <summary>"Token maliyetleri" sekmesindeki tabloyu CostTable verisiyle günceller.</summary>
    public void UpdateCostTable(CostTable table, bool lightGlass)
    {
        string sig = BuildCostSignature(table, lightGlass);
        if (sig == _lastCostSignature) return;
        _lastCostSignature = sig;

        CostRowsPanel.Children.Clear();

        var primaryFg = lightGlass ? LightSelectedFg : DarkSelectedFg;
        var mutedFg = lightGlass ? LightMutedFg : DarkMutedFg;

        if (table.Rows.Count == 0)
        {
            CostsEmptyText.Visibility = Visibility.Visible;
        }
        else
        {
            CostsEmptyText.Visibility = Visibility.Collapsed;
            for (int i = 0; i < table.Rows.Count; i++)
                CostRowsPanel.Children.Add(BuildCostRowElement(table.Rows[i], primaryFg, mutedFg));
        }

        TotalTokensText.Text = TokenFormatter.Format(table.TotalTokens);
        TotalCostText.Text = table.TotalCostUsd is decimal totalCost ? UsageFormatter.Cost(totalCost) : "—";
        TotalCostText.Foreground = table.TotalCostUsd.HasValue ? primaryFg : mutedFg;
    }

    static Grid BuildCostRowElement(CostRow row, Brush primaryFg, Brush mutedFg)
    {
        var grid = new Grid { Height = 24, Margin = new Thickness(2, 0, 2, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(62) });

        // Kaynak: simge + ad
        var sourceStack = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var iconHost = new Grid { Width = 14, Height = 14, VerticalAlignment = VerticalAlignment.Center };
        var iconPath = new Path
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
        };
        var fallback = new TextBlock
        {
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
        };
        SourceIcons.ApplyTo(row.Source, iconPath, fallback, SourceIcons.BrushFor(row.Source), 13);
        iconHost.Children.Add(iconPath);
        iconHost.Children.Add(fallback);

        var nameText = new TextBlock
        {
            Text = row.Source,
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(6, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        sourceStack.Children.Add(iconHost);
        sourceStack.Children.Add(nameText);
        Grid.SetColumn(sourceStack, 0);
        grid.Children.Add(sourceStack);

        // Kalan
        var remText = new TextBlock
        {
            Text = row.RemainingPercent is double rem ? LimitFormatter.Percent(rem) : "—",
            FontSize = 11.5,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = row.RemainingPercent is double r
                ? (r <= 10.0 ? DangerBrush : primaryFg)
                : mutedFg,
        };
        Grid.SetColumn(remText, 1);
        grid.Children.Add(remText);

        // Token
        var tokText = new TextBlock
        {
            Text = TokenFormatter.Format(row.Tokens),
            FontSize = 11.5,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(tokText, 2);
        grid.Children.Add(tokText);

        // Maliyet
        var costText = new TextBlock
        {
            Text = row.CostUsd is decimal cost ? UsageFormatter.Cost(cost) : "—",
            FontSize = 11.5,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = row.CostUsd.HasValue ? primaryFg : mutedFg,
        };
        Grid.SetColumn(costText, 3);
        grid.Children.Add(costText);

        return grid;
    }

    static string BuildCostSignature(CostTable table, bool lightGlass)
    {
        var sb = new StringBuilder(128);
        sb.Append(lightGlass ? 'L' : 'D').Append('|')
          .Append(table.TotalTokens).Append('|')
          .Append(table.TotalCostUsd?.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) ?? "-");
        for (int i = 0; i < table.Rows.Count; i++)
        {
            var r = table.Rows[i];
            sb.Append(';').Append(r.Source).Append(':')
              .Append(r.RemainingPercent is double rem ? ((int)Math.Round(rem)).ToString() : "-")
              .Append(':').Append(r.Tokens)
              .Append(':').Append(r.CostUsd?.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) ?? "-");
        }
        return sb.ToString();
    }

    void ApplyTabState()
    {
        SidebarTab.Visibility = _activeTab == 0 ? Visibility.Visible : Visibility.Collapsed;
        CostsTab.Visibility = _activeTab == 1 ? Visibility.Visible : Visibility.Collapsed;
        StyleSegment(TabSidebarBtn, _activeTab == 0, _lightGlass);
        StyleSegment(TabCostsBtn, _activeTab == 1, _lightGlass);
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

    void TabSidebar_Click(object sender, RoutedEventArgs e)
    {
        if (_activeTab == 0) return;
        _activeTab = 0;
        ApplyTabState();
    }

    void TabCosts_Click(object sender, RoutedEventArgs e)
    {
        if (_activeTab == 1) return;
        _activeTab = 1;
        ApplyTabState();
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

    void PinnedToggle_Click(object sender, RoutedEventArgs e)
    {
        if (!_syncing) SidebarPinnedToggled?.Invoke(PinnedToggle.IsChecked == true);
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
