using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using GlassIsland.Core;

namespace GlassIsland.App;

internal partial class SettingsWindow
{
    static readonly SolidColorBrush TouchPadBg = Frozen(Color.FromRgb(0x13, 0x16, 0x1E));
    static readonly SolidColorBrush TouchPadBorder = Frozen(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF));

    void BuildTouch()
    {
        Switch(Lang.T("Kenar hareketleri"),
            Lang.T("Parmağını dokunmatik yüzeyin kenarında kaydırarak sesi, parlaklığı ve videoyu ayarla."),
            () => _settings.TouchEdges,
            v => _settings.TouchEdges = v);

        var items = new (string Edge, string Action, double Left, double Top, double Width, double Height, CornerRadius Radius, bool IsCorner)[]
        {
            (Lang.T("Sağ kenar"), Lang.T("Yukarı ya da aşağı kaydır: ses"), 290, 52, 42, 113, new CornerRadius(5), false),
            (Lang.T("Sol kenar"), Lang.T("Yukarı ya da aşağı kaydır: ekran parlaklığı"), 6, 52, 42, 113, new CornerRadius(5), false),
            (Lang.T("Alt kenar"), Lang.T("Sağa ya da sola kaydır: videoyu veya şarkıyı sar. Bir kez dokun: duraklat ya da sürdür"), 6, 169, 326, 38, new CornerRadius(5, 5, 8, 8), false),
            (Lang.T("Sağ üst köşe"), Lang.T("İki kez dokun: sesi kapat ya da aç"), 290, 6, 42, 42, new CornerRadius(5, 8, 5, 5), true),
        };

        var guide = new StackPanel();
        guide.Children.Add(new TextBlock
        {
            Text = Lang.T("Hangi kenar ne yapar?"),
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = TextBrush,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(4, 10, 4, 8),
        });

        var zoneShapes = new Border[items.Length];
        var zoneBadges = new Border[items.Length];
        var rowCards = new Border[items.Length];
        var rowBadges = new Border[items.Length];
        var toggles = new ToggleButton[items.Length];
        var edges = new (Func<bool> Get, Action<bool> Set)[]
        {
            (() => _settings.TouchRight, v => _settings.TouchRight = v),
            (() => _settings.TouchLeft, v => _settings.TouchLeft = v),
            (() => _settings.TouchBottom, v => _settings.TouchBottom = v),
            (() => _settings.TouchCorner, v => _settings.TouchCorner = v),
        };

        var canvas = new Canvas { Width = 338, Height = 213 };
        var listPanel = new StackPanel();

        for (int i = 0; i < items.Length; i++)
        {
            var item = items[i];
            string number = (i + 1).ToString();

            var padBadge = TouchNumberBadge(number);
            var zone = new Border
            {
                Width = item.Width,
                Height = item.Height,
                CornerRadius = item.Radius,
                Child = padBadge,
            };
            Canvas.SetLeft(zone, item.Left);
            Canvas.SetTop(zone, item.Top);
            canvas.Children.Add(zone);
            zoneShapes[i] = zone;
            zoneBadges[i] = padBadge;

            var listBadge = TouchNumberBadge(number);
            listBadge.VerticalAlignment = VerticalAlignment.Top;
            listBadge.Margin = new Thickness(0, 1, 10, 0);

            var rowGrid = new Grid();
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Grid.SetColumn(listBadge, 0);
            rowGrid.Children.Add(listBadge);

            var textStack = new StackPanel();
            textStack.Children.Add(new TextBlock
            {
                Text = item.Edge,
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                Foreground = TextBrush,
                TextWrapping = TextWrapping.Wrap,
            });
            textStack.Children.Add(new TextBlock
            {
                Text = item.Action,
                FontSize = 12,
                Opacity = 0.68,
                Foreground = TextBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0),
            });
            Grid.SetColumn(textStack, 1);
            rowGrid.Children.Add(textStack);

            var edge = edges[i];
            var toggle = new ToggleButton
            {
                Style = (Style)Resources["Switch"],
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0),
            };
            AutomationProperties.SetName(toggle, item.Edge);
            toggle.Click += (_, _) =>
            {
                edge.Set(toggle.IsChecked == true);
                _apply(_settings);
                Reload();
            };
            Grid.SetColumn(toggle, 2);
            rowGrid.Children.Add(toggle);
            toggles[i] = toggle;

            var row = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(0, 0, 0, i < items.Length - 1 ? 2 : 0),
                Background = Brushes.Transparent,
                Child = rowGrid,
            };
            listPanel.Children.Add(row);
            rowCards[i] = row;
            rowBadges[i] = listBadge;
        }

        var pad = new Border
        {
            Width = 340,
            Height = 215,
            CornerRadius = new CornerRadius(14),
            Background = TouchPadBg,
            BorderBrush = TouchPadBorder,
            BorderThickness = new Thickness(1),
            Child = canvas,
        };
        AutomationProperties.SetName(pad,
            string.Join("\n", items.Select((item, i) => $"{i + 1}. {item.Edge} - {item.Action}")));

        var padHost = new Viewbox
        {
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            MaxWidth = 340,
            MaxHeight = 215,
            VerticalAlignment = VerticalAlignment.Center,
            Child = pad,
        };

        var guideGrid = new Grid();
        var col0 = new ColumnDefinition();
        var col1 = new ColumnDefinition();
        guideGrid.ColumnDefinitions.Add(col0);
        guideGrid.ColumnDefinitions.Add(col1);
        guideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        guideGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        Grid.SetRow(padHost, 0);
        Grid.SetColumn(padHost, 0);
        guideGrid.Children.Add(padHost);
        guideGrid.Children.Add(listPanel);

        bool? sideBySide = null;
        void ApplyLayout(double width)
        {
            bool wide = width >= 600;
            if (sideBySide == wide) return;
            sideBySide = wide;
            if (wide)
            {
                col0.Width = GridLength.Auto;
                col1.Width = new GridLength(1, GridUnitType.Star);
                padHost.HorizontalAlignment = HorizontalAlignment.Left;
                Grid.SetRow(listPanel, 0);
                Grid.SetColumn(listPanel, 1);
                listPanel.Margin = new Thickness(18, 0, 0, 0);
                listPanel.VerticalAlignment = VerticalAlignment.Center;
            }
            else
            {
                col0.Width = new GridLength(1, GridUnitType.Star);
                col1.Width = new GridLength(0);
                padHost.HorizontalAlignment = HorizontalAlignment.Center;
                Grid.SetRow(listPanel, 1);
                Grid.SetColumn(listPanel, 0);
                listPanel.Margin = new Thickness(0, 14, 0, 0);
                listPanel.VerticalAlignment = VerticalAlignment.Top;
            }
        }
        ApplyLayout(0);
        guideGrid.SizeChanged += (_, e) => ApplyLayout(e.NewSize.Width);

        guide.Children.Add(Card(guideGrid));

        guide.Children.Add(new TextBlock
        {
            Text = Lang.T("Hareket kenarda başlamalı. İki parmakla kaydırma ve normal imleç kullanımı değişmez. Sarma yalnızca oynatıcı izin veriyorsa çalışır."),
            FontSize = 12,
            Opacity = 0.55,
            Foreground = TextBrush,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(4, 2, 4, 0),
        });

        Rows.Children.Add(guide);

        SolidColorBrush stripIdle = Brushes.Transparent;
        SolidColorBrush stripHover = Brushes.Transparent;
        SolidColorBrush cornerIdle = Brushes.Transparent;
        SolidColorBrush cornerHover = Brushes.Transparent;
        SolidColorBrush badgeIdle = Brushes.Transparent;
        SolidColorBrush badgeHover = Brushes.Transparent;
        int hovered = -1;

        void RebuildBrushes()
        {
            var accent = IslandLook.Accent(_settings.Accent);
            var soft = Color.FromRgb((byte)accent.Soft.R, (byte)accent.Soft.G, (byte)accent.Soft.B);
            var strong = Color.FromRgb((byte)accent.Strong.R, (byte)accent.Strong.G, (byte)accent.Strong.B);
            stripIdle = Frozen(Color.FromArgb(0x28, soft.R, soft.G, soft.B));
            stripHover = Frozen(Color.FromArgb(0x5A, soft.R, soft.G, soft.B));
            cornerIdle = Frozen(Color.FromArgb(0x3E, soft.R, soft.G, soft.B));
            cornerHover = Frozen(Color.FromArgb(0x74, soft.R, soft.G, soft.B));
            badgeIdle = Frozen(Color.FromArgb(0xCC, strong.R, strong.G, strong.B));
            badgeHover = Frozen(strong);
        }

        void PaintZones()
        {
            for (int i = 0; i < items.Length; i++)
            {
                bool active = hovered == i;
                zoneShapes[i].Background = items[i].IsCorner
                    ? (active ? cornerHover : cornerIdle)
                    : (active ? stripHover : stripIdle);
                zoneBadges[i].Background = active ? badgeHover : badgeIdle;
                rowCards[i].Background = active ? RowHoverBg : Brushes.Transparent;
                rowBadges[i].Background = active ? badgeHover : badgeIdle;
            }
        }

        for (int i = 0; i < items.Length; i++)
        {
            int index = i;
            MouseEventHandler enter = (_, _) =>
            {
                hovered = index;
                PaintZones();
            };
            MouseEventHandler leave = (_, _) =>
            {
                if (hovered != index) return;
                hovered = -1;
                PaintZones();
            };
            zoneShapes[index].MouseEnter += enter;
            zoneShapes[index].MouseLeave += leave;
            rowCards[index].MouseEnter += enter;
            rowCards[index].MouseLeave += leave;
        }

        RebuildBrushes();
        PaintZones();

        _refreshers.Add(() =>
        {
            guide.Opacity = _settings.TouchEdges ? 1.0 : 0.5;
            for (int i = 0; i < items.Length; i++)
            {
                bool on = edges[i].Get();
                toggles[i].IsChecked = on;
                toggles[i].IsEnabled = _settings.TouchEdges;
                zoneShapes[i].Opacity = on ? 1.0 : 0.25;
            }
            RebuildBrushes();
            PaintZones();
        });
    }

    static Border TouchNumberBadge(string text) => new()
    {
        Width = 20,
        Height = 20,
        CornerRadius = new CornerRadius(10),
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock
        {
            Text = text,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        },
    };
}
