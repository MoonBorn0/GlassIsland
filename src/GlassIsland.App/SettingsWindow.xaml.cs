using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GlassIsland.App.Native;
using GlassIsland.App.Services;
using GlassIsland.Core;
using Screen = System.Windows.Forms.Screen;
using WpfDock = System.Windows.Controls.Dock;

namespace GlassIsland.App;

internal partial class SettingsWindow : Window
{
    internal enum SettingsPage { General, Customize, Island, Dock, Launcher, Touch, Workspaces, Quiet, Ai }

    static readonly SolidColorBrush RowBg = Frozen(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush RowHoverBg = Frozen(Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush SegmentTrackBg = Frozen(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush WarningBrush = Frozen(Color.FromRgb(0xFF, 0xB5, 0x47));
    static readonly SolidColorBrush SuccessBrush = Frozen(Color.FromRgb(0x86, 0xE0, 0xAC));
    static readonly SolidColorBrush TextBrush = Frozen(Color.FromRgb(0xF5, 0xF7, 0xFF));
    static readonly SolidColorBrush SmokeSwatchBorder = Frozen(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));
    static readonly SolidColorBrush ClearSwatchBorder = Frozen(Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF));

    static readonly (SettingsPage Page, string Glyph, string NavTitle, string PageTitle)[] Pages =
    {
        (SettingsPage.General, "\uE713", "Genel", "Genel"),
        (SettingsPage.Customize, "\uE70F", "Kişiselleştir", "Barları kişiselleştir"),
        (SettingsPage.Island, "\uE771", "Ada", "Ada"),
        (SettingsPage.Dock, "\uE737", "Dock", "Dock ve görev çubuğu"),
        (SettingsPage.Launcher, "\uE721", "Başlatıcı", "Başlatıcı ve ekran görüntüsü"),
        (SettingsPage.Touch, "\uEFA5", "Dokunmatik yüzey", "Dokunmatik yüzey"),
        (SettingsPage.Workspaces, "\uE8A9", "Çalışma düzenleri", "Çalışma düzenleri"),
        (SettingsPage.Quiet, "\uE708", "Sessizlik ve oyun", "Sessizlik ve oyun"),
        (SettingsPage.Ai, "\uE99A", "Yapay zekâ", "Yapay zekâ"),
    };

    readonly AppSettings _settings;
    readonly Action<AppSettings> _apply;
    readonly WorkspaceService _workspaces;
    readonly List<Action> _refreshers = new();
    readonly List<DispatcherTimer> _timers = new();

    SettingsPage _page = SettingsPage.General;
    bool _reloading;
    bool _buildingNav;
    bool _closed;
    Action? _cancelRename;
    StackPanel? _workspaceCards;
    TextBlock? _workspaceStatus;

    internal SettingsWindow(AppSettings settings, Action<AppSettings> apply, WorkspaceService workspaces)
    {
        _settings = settings;
        _apply = apply;
        _workspaces = workspaces;
        InitializeComponent();

        ApplyAccent();
        UpdateChromeTexts();
        BuildNav();
        SelectPage(SettingsPage.General);

        Activated += (_, _) => Reload();
        Lang.Changed += OnLangChanged;
        _workspaces.List.Changed += OnWorkspacesChanged;
        Closed += OnClosed;
    }

    internal void ShowPage(SettingsPage page)
    {
        SelectPage(page);
        Reload();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        if (!IsVisible) Show();
        Activate();
    }

    internal void Reload()
    {
        if (_closed) return;
        _reloading = true;
        try
        {
            ApplyAccent();
            foreach (var refresh in _refreshers) refresh();
        }
        finally
        {
            _reloading = false;
        }
    }

    void OnClosed(object? sender, EventArgs e)
    {
        _closed = true;
        StopTimers();
        Lang.Changed -= OnLangChanged;
        _workspaces.List.Changed -= OnWorkspacesChanged;
    }

    void OnLangChanged()
    {
        if (_closed) return;
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(OnLangChanged);
            return;
        }
        UpdateChromeTexts();
        BuildNav();
        BuildCurrentPage();
    }

    void OnWorkspacesChanged()
    {
        if (_closed) return;
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(OnWorkspacesChanged);
            return;
        }
        if (_page == SettingsPage.Workspaces && _workspaceCards != null)
            RebuildWorkspaceCards();
    }

    void UpdateChromeTexts()
    {
        var close = Lang.T("Kapat");
        CloseButton.ToolTip = close;
        AutomationProperties.SetName(CloseButton, close);
        AutomationProperties.SetName(Nav, Lang.T("Ayarlar"));
    }

    void ApplyAccent()
    {
        var accent = IslandLook.Accent(_settings.Accent);
        Resources["AccentBrush"] = Frozen(Color.FromRgb((byte)accent.Soft.R, (byte)accent.Soft.G, (byte)accent.Soft.B));
        Resources["AccentFillBrush"] = Frozen(Color.FromRgb((byte)accent.Strong.R, (byte)accent.Strong.G, (byte)accent.Strong.B));
    }

    void BuildNav()
    {
        _buildingNav = true;
        try
        {
            var iconFont = (FontFamily)FindResource("IconFont");
            Nav.Items.Clear();
            foreach (var p in Pages)
            {
                var label = Lang.T(p.NavTitle);
                var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                panel.Children.Add(new TextBlock
                {
                    FontFamily = iconFont,
                    Text = p.Glyph,
                    FontSize = 15,
                    Width = 22,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 10, 0),
                });
                panel.Children.Add(new TextBlock
                {
                    Text = label,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                });
                var item = new ListBoxItem { Content = panel, Tag = p.Page };
                AutomationProperties.SetName(item, label);
                Nav.Items.Add(item);
            }
            Nav.SelectedIndex = (int)_page;
        }
        finally
        {
            _buildingNav = false;
        }
    }

    void Nav_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_buildingNav || Nav.SelectedItem is not ListBoxItem { Tag: SettingsPage page }) return;
        SelectPage(page);
    }

    void SelectPage(SettingsPage page)
    {
        _page = page;
        if (!_buildingNav && Nav.SelectedIndex != (int)page)
        {
            _buildingNav = true;
            try { Nav.SelectedIndex = (int)page; }
            finally { _buildingNav = false; }
        }
        BuildCurrentPage();
    }

    void BuildCurrentPage()
    {
        StopTimers();
        _cancelRename = null;
        _workspaceCards = null;
        _workspaceStatus = null;
        _refreshers.Clear();
        Rows.Children.Clear();
        PageScroll.ScrollToTop();

        PageHeading.Text = Lang.T(Pages[(int)_page].PageTitle);

        switch (_page)
        {
            case SettingsPage.General: BuildGeneral(); break;
            case SettingsPage.Customize: BuildCustomize(); break;
            case SettingsPage.Island: BuildIsland(); break;
            case SettingsPage.Dock: BuildDock(); break;
            case SettingsPage.Launcher: BuildLauncher(); break;
            case SettingsPage.Touch: BuildTouch(); break;
            case SettingsPage.Workspaces: BuildWorkspaces(); break;
            case SettingsPage.Quiet: BuildQuiet(); break;
            case SettingsPage.Ai: BuildAi(); break;
        }

        Reload();
    }

    // ---------- Pages ----------

    void BuildGeneral()
    {
        Choice("Dil / Language", null,
            new[] { ("", "Türkçe"), ("en", "English") },
            () => _settings.Language,
            v => _settings.Language = v);

        Switch(Lang.T("Windows ile başlat"),
            Lang.T("Oturum açıldığında GlassIsland kendiliğinden başlar."),
            () => _settings.StartWithWindows,
            v => _settings.StartWithWindows = v);

        Switch(Lang.T("Yeni sürümü haber ver"),
            Lang.T("Günde bir kez yeni sürüm olup olmadığına bakar."),
            () => _settings.CheckUpdates,
            v => _settings.CheckUpdates = v);

        if (UpdateService.Available is { } found)
        {
            ButtonRow(Lang.F("Yeni sürümü indir ({0})", found.Version), null,
                () => Lang.T("İndirme sayfasını aç"),
                () => UpdateService.Open(found),
                accent: true);
        }

        var v = typeof(SettingsWindow).Assembly.GetName().Version;
        string version = v != null ? $"{v.Major}.{v.Minor}.{v.Build}" : "";
        Rows.Children.Add(new TextBlock
        {
            Text = string.IsNullOrEmpty(version) ? "GlassIsland" : $"GlassIsland {version}",
            FontSize = 12,
            Opacity = 0.5,
            Margin = new Thickness(4, 10, 0, 0),
        });
    }

    void BuildCustomize()
    {
        Rows.Children.Add(new TextBlock
        {
            Text = Lang.T("Kullanmadığın parçaya tıkla: bardan kalkar ve arkada çalışmaz. Geri eklemek için yeniden tıkla."),
            FontSize = 12.5,
            Opacity = 0.65,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(4, 0, 4, 14),
        });

        var island = BarCard(Lang.T("Ada"), Lang.T("Kapalıyken yalnızca not hatırlatmaları için görünür."),
            () => _settings.Island, v => _settings.Island = v);
        AddParts(island, BarItems.Pages, Lang.T("Sayfalar"));
        var events = AddParts(island, BarItems.Events, Lang.T("Kendiliğinden görünenler"));
        events.Children.Add(PartTile("\uE896", Lang.T("İndirmeler"),
            () => _settings.ShowDownloads, v => _settings.ShowDownloads = v,
            Lang.T("İndirilenler klasöründeki aktif indirmeleri takip eder.")));
        events.Children.Add(PartTile("\uE90B", Lang.T("Şarkı sözleri"),
            () => _settings.ShowLyrics, v => _settings.ShowLyrics = v,
            Lang.T("Çalan şarkının sözlerini satır satır gösterir. Bunun için şarkı ve sanatçı adı lrclib.net sitesine gönderilir.")));
        events.Children.Add(PartTile("\uE7BA", Lang.T("Yoran uygulama uyarısı"),
            () => _settings.StrainAlerts, v => _settings.StrainAlerts = v,
            Lang.T("İşlemci ya da bellek 1 dakika boyunca %90'ın üstünde kalırsa haber verir.")));
        events.Children.Add(PartTile("\uEA8F", Lang.T("Windows bildirimleri"),
            () => _settings.IslandNotifications, v => _settings.IslandNotifications = v,
            Lang.T("Bildirimler yalnızca adada çıkar. Windows'un kendi kutusu kapanır, bildirimler merkezde kalır.")));
        events.Children.Add(PartTile("\uE76E", Lang.T("Evcil hayvan (Civciv)"),
            () => _settings.Pet, v => _settings.Pet = v,
            Lang.T("Kapalı adada oturur, ada açılınca içinde gezer, zıplar ve süzülür.")));

        var warning = new TextBlock
        {
            Text = Lang.T("Windows bildirimlere erişime izin vermiyor. Ayarlar > Gizlilik ve güvenlik > Bildirimler bölümünden masaüstü uygulamalarına izin verebilirsin."),
            FontSize = 12,
            Foreground = WarningBrush,
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
        };
        island.Children.Add(warning);
        _refreshers.Add(() => warning.Visibility = _settings.IslandNotifications && !NotificationService.Allowed
            ? Visibility.Visible : Visibility.Collapsed);

        var dock = BarCard(Lang.T("Dock"), Lang.T("Uygulama eklemek ya da çıkarmak için dock'taki simgeye sağ tıkla."),
            () => _settings.Dock, SetDock);
        AddParts(dock, BarItems.Dock);

        var side = BarCard(Lang.T("Kenar çubuğu"),
            Lang.T("Ana ekranın sol kenarındaki ince kulptan açılır: projeler, dosyalar ve bugün."),
            () => _settings.SidePanel, v => _settings.SidePanel = v);
        AddParts(side, BarItems.Side);
    }

    StackPanel BarCard(string title, string? description, Func<bool> get, Action<bool> set)
    {
        var toggle = new ToggleButton { Style = (Style)Resources["Switch"] };
        AutomationProperties.SetName(toggle, title);
        var stack = new StackPanel();
        stack.Children.Add(RowHeader(title, description, toggle, bar: true));
        var parts = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        stack.Children.Add(parts);
        Rows.Children.Add(Card(stack));

        toggle.Click += (_, _) =>
        {
            if (_reloading) return;
            set(toggle.IsChecked == true);
            _apply(_settings);
            Reload();
        };
        _refreshers.Add(() => toggle.IsChecked = parts.IsEnabled = get());
        return parts;
    }

    WrapPanel AddParts(StackPanel stack, IEnumerable<BarItem> items, string? label = null)
    {
        if (label != null)
        {
            stack.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 12,
                Opacity = 0.65,
                Margin = new Thickness(0, 0, 0, 6),
            });
        }
        var tiles = new WrapPanel();
        foreach (var item in items)
            tiles.Children.Add(PartTile(item.Glyph, Lang.T(item.Name),
                () => _settings.Shows(item.Key), on => _settings.Show(item.Key, on)));
        stack.Children.Add(tiles);
        return tiles;
    }

    ToggleButton PartTile(string glyph, string name, Func<bool> get, Action<bool> set, string? tooltip = null)
    {
        var tile = new ToggleButton
        {
            Style = (Style)Resources["PartTile"],
            Tag = glyph,
            Content = name,
            ToolTip = tooltip,
        };
        AutomationProperties.SetName(tile, name);
        tile.Click += (_, _) =>
        {
            if (_reloading) return;
            set(tile.IsChecked == true);
            _apply(_settings);
            Reload();
        };
        _refreshers.Add(() => tile.IsChecked = get());
        return tile;
    }

    void BuildIsland()
    {
        ScreenRow();
        AccentRow();
        GlassColorRow();

        Choice(Lang.T("Ada boyu"), null,
            IslandLook.Sizes.Select(s => (s.Key, Lang.T(s.Name))),
            () => _settings.IslandSize,
            v => _settings.IslandSize = v);

        Choice(Lang.T("Köşeler"), null,
            IslandLook.Corners.Select(c => (c.Key, Lang.T(c.Name))),
            () => _settings.IslandCorners,
            v => _settings.IslandCorners = v);

        Switch(Lang.T("Cam efekti (yarı saydam)"), null,
            () => _settings.Acrylic,
            v => _settings.Acrylic = v);

        Switch(Lang.T("Açık renk cam"), null,
            () => _settings.LightGlass,
            v => _settings.LightGlass = v);

        Switch(Lang.T("Windows ses kutusunu gizle"), null,
            () => _settings.HideNativeOsd,
            v => _settings.HideNativeOsd = v);

        Switch(Lang.T("Pano geçmişi (yalnızca bellekte)"), null,
            () => _settings.ClipboardHistory,
            v => _settings.ClipboardHistory = v);
    }

    void SetDock(bool on)
    {
        _settings.Dock = on;
        if (!on) _settings.ReplaceTaskbar = false;
    }

    void BuildDock()
    {
        Switch(Lang.T("Dock (Windows görev çubuğu otomatik gizlenir)"), null,
            () => _settings.Dock, SetDock);

        Switch(Lang.T("Windows görev çubuğunun yerini al"),
            Lang.T("Dock açıkken ana ekrandaki görev çubuğunu tamamen gizler."),
            () => _settings.Dock && _settings.ReplaceTaskbar,
            v =>
            {
                _settings.ReplaceTaskbar = v;
                if (v) _settings.Dock = true;
            });

        Switch(Lang.T("Dock'un eski görünümü (yüzen cam)"), null,
            () => _settings.FloatingDock,
            v => _settings.FloatingDock = v);

        Switch(Lang.T("Görev çubuğunu cam yap"), null,
            () => _settings.TaskbarTint,
            v => _settings.TaskbarTint = v);
    }

    void BuildLauncher()
    {
        Switch(Lang.T("Dosyaları da ara"),
            Lang.T("Windows'un arama dizinini kullanır, dışarı bir şey gönderilmez"),
            () => _settings.FileSearch,
            v => _settings.FileSearch = v);

        Switch(Lang.T("Döviz çevirme"),
            Lang.T("Kurlar Merkez Bankası'ndan (TCMB) indirilir. Yazdığın tutar gönderilmez."),
            () => _settings.Currency,
            v => _settings.Currency = v);

        Switch(Lang.T("Ctrl+PrtScn ile ekran görüntüsü"),
            Lang.T("Alan seç, kopyala, rafa at ya da görüntüdeki yazıyı al"),
            () => _settings.SnipHotkey,
            v => _settings.SnipHotkey = v);
    }

    void BuildWorkspaces()
    {
        var placeholderText = Lang.T("Düzenin adı, ör. Ders");
        var saveLabel = Lang.T("Şu anki pencereleri kaydet");

        var inputGrid = new Grid();
        inputGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        inputGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var boxHost = new Grid();
        var nameBox = new TextBox
        {
            Style = (Style)Resources["DarkTextBox"],
            MaxLength = WorkspaceList.MaxName,
            MinHeight = 34,
        };
        AutomationProperties.SetName(nameBox, placeholderText);

        var placeholder = new TextBlock
        {
            Text = placeholderText,
            FontSize = 13,
            Opacity = 0.45,
            Margin = new Thickness(11, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        nameBox.TextChanged += (_, _) =>
            placeholder.Visibility = nameBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

        boxHost.Children.Add(nameBox);
        boxHost.Children.Add(placeholder);
        Grid.SetColumn(boxHost, 0);
        inputGrid.Children.Add(boxHost);

        var saveBtn = new Button
        {
            Style = (Style)Resources["AccentButton"],
            Content = saveLabel,
            Margin = new Thickness(10, 0, 0, 0),
            MinHeight = 34,
        };
        AutomationProperties.SetName(saveBtn, saveLabel);
        Grid.SetColumn(saveBtn, 1);
        inputGrid.Children.Add(saveBtn);

        _workspaceStatus = new TextBlock
        {
            FontSize = 12,
            Margin = new Thickness(2, 8, 0, 0),
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
        };

        async Task SaveNewAsync()
        {
            var name = nameBox.Text.Trim();
            if (name.Length == 0)
            {
                nameBox.Focus();
                return;
            }
            saveBtn.IsEnabled = nameBox.IsEnabled = false;
            try
            {
                var windows = await Task.Run(() => WorkspaceService.Current());
                if (_closed) return;
                bool ok = _workspaces.List.Save(name, windows);
                if (ok) nameBox.Text = "";
                ShowWorkspaceStatus(ok, windows.Count);
            }
            finally
            {
                if (!_closed) saveBtn.IsEnabled = nameBox.IsEnabled = true;
            }
        }

        saveBtn.Click += (_, _) => _ = SaveNewAsync();
        nameBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                _ = SaveNewAsync();
            }
        };

        var topStack = new StackPanel();
        topStack.Children.Add(inputGrid);
        topStack.Children.Add(_workspaceStatus);
        Rows.Children.Add(Card(topStack));

        _workspaceCards = new StackPanel();
        Rows.Children.Add(_workspaceCards);
        RebuildWorkspaceCards();
    }

    void ShowWorkspaceStatus(bool ok, int count)
    {
        if (_workspaceStatus == null) return;
        _workspaceStatus.Text = ok
            ? Lang.F("{0} pencere kaydedildi", count)
            : Lang.T("Kaydedilecek pencere bulunamadı");
        _workspaceStatus.Foreground = ok ? SuccessBrush : WarningBrush;
        _workspaceStatus.Visibility = Visibility.Visible;
    }

    void RebuildWorkspaceCards()
    {
        if (_workspaceCards == null) return;
        StopTimers();
        _cancelRename = null;
        _workspaceCards.Children.Clear();

        var items = _workspaces.List.Items;
        if (items.Count == 0)
        {
            _workspaceCards.Children.Add(new TextBlock
            {
                Text = Lang.T("Pencerelerini istediğin gibi yerleştir, bir ad yaz ve kaydet. Sonra tek tıkla aynı düzene dönersin."),
                FontSize = 13,
                Opacity = 0.6,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(6, 12, 6, 0),
            });
            return;
        }

        foreach (var workspace in items)
            _workspaceCards.Children.Add(BuildWorkspaceCard(workspace));
    }

    Border BuildWorkspaceCard(Workspace workspace)
    {
        var dock = new DockPanel { LastChildFill = true };

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0),
        };
        DockPanel.SetDock(actions, WpfDock.Right);

        var openLabel = Lang.T("Aç");
        var openBtn = new Button
        {
            Style = (Style)Resources["ActionButton"],
            Content = openLabel,
            Margin = new Thickness(0, 0, 6, 0),
        };
        AutomationProperties.SetName(openBtn, $"{openLabel}: {workspace.Name}");
        openBtn.Click += (_, _) => _ = _workspaces.OpenAsync(workspace);
        actions.Children.Add(openBtn);

        var updateLabel = Lang.T("Güncelle");
        var confirmLabel = Lang.T("Emin misin?");
        var updateBtn = new Button
        {
            Style = (Style)Resources["ActionButton"],
            Content = updateLabel,
            Margin = new Thickness(0, 0, 6, 0),
        };
        AutomationProperties.SetName(updateBtn, $"{updateLabel}: {workspace.Name}");
        AttachInlineConfirm(updateBtn,
            enterConfirm: () =>
            {
                updateBtn.Content = confirmLabel;
                updateBtn.Style = (Style)Resources["AccentButton"];
            },
            reset: () =>
            {
                updateBtn.Content = updateLabel;
                updateBtn.Style = (Style)Resources["ActionButton"];
            },
            confirmed: async () =>
            {
                updateBtn.IsEnabled = false;
                try
                {
                    var windows = await Task.Run(() => WorkspaceService.Current());
                    if (_closed) return;
                    bool ok = _workspaces.List.Save(workspace.Name, windows);
                    ShowWorkspaceStatus(ok, windows.Count);
                }
                finally
                {
                    if (!_closed) updateBtn.IsEnabled = true;
                }
            });
        actions.Children.Add(updateBtn);

        var renameLabel = Lang.T("Yeniden adlandır");
        var renameBtn = new Button
        {
            Style = (Style)Resources["IconActionButton"],
            Content = "\uE70F",
            ToolTip = renameLabel,
            Margin = new Thickness(0, 0, 6, 0),
        };
        AutomationProperties.SetName(renameBtn, $"{renameLabel}: {workspace.Name}");
        actions.Children.Add(renameBtn);

        var deleteLabel = Lang.T("Sil");
        var deleteBtn = new Button
        {
            Style = (Style)Resources["IconActionButton"],
            Content = "\uE74D",
            ToolTip = deleteLabel,
        };
        AutomationProperties.SetName(deleteBtn, $"{deleteLabel}: {workspace.Name}");
        AttachInlineConfirm(deleteBtn,
            enterConfirm: () =>
            {
                deleteBtn.Style = (Style)Resources["DangerButton"];
                deleteBtn.Content = confirmLabel;
            },
            reset: () =>
            {
                deleteBtn.Style = (Style)Resources["IconActionButton"];
                deleteBtn.Content = "\uE74D";
            },
            confirmed: () =>
            {
                _workspaces.List.Remove(workspace.Name);
                return Task.CompletedTask;
            });
        actions.Children.Add(deleteBtn);

        dock.Children.Add(actions);

        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var nameHost = new Grid();
        var nameBlock = new TextBlock
        {
            Text = workspace.Name,
            FontSize = 13.5,
            FontWeight = FontWeights.Medium,
            Foreground = TextBrush,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
        };
        nameHost.Children.Add(nameBlock);
        left.Children.Add(nameHost);

        var apps = string.Join(" · ", workspace.Windows
            .Select(w => w.Name)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.CurrentCultureIgnoreCase));
        if (apps.Length > 0)
        {
            left.Children.Add(new TextBlock
            {
                Text = apps,
                FontSize = 12,
                Opacity = 0.65,
                Margin = new Thickness(0, 3, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextWrapping = TextWrapping.NoWrap,
                ToolTip = apps,
            });
        }
        dock.Children.Add(left);

        renameBtn.Click += (_, _) =>
        {
            _cancelRename?.Invoke();
            var edit = new TextBox
            {
                Style = (Style)Resources["DarkTextBox"],
                Text = workspace.Name,
                MaxLength = WorkspaceList.MaxName,
                Padding = new Thickness(8, 3, 8, 3),
                FontSize = 13,
            };
            AutomationProperties.SetName(edit, $"{renameLabel}: {workspace.Name}");

            bool finished = false;
            void Cancel()
            {
                if (finished) return;
                finished = true;
                if (_cancelRename == Cancel) _cancelRename = null;
                nameHost.Children.Remove(edit);
                nameBlock.Visibility = Visibility.Visible;
            }

            void Commit()
            {
                if (finished) return;
                finished = true;
                if (_cancelRename == Cancel) _cancelRename = null;
                var next = edit.Text.Trim();
                nameHost.Children.Remove(edit);
                nameBlock.Visibility = Visibility.Visible;
                if (next.Length > 0 && !string.Equals(next, workspace.Name, StringComparison.CurrentCulture))
                    _workspaces.List.Rename(workspace.Name, next);
            }

            edit.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    Commit();
                }
                else if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    Cancel();
                    renameBtn.Focus();
                }
            };
            edit.LostKeyboardFocus += (_, _) => Cancel();

            _cancelRename = Cancel;
            nameBlock.Visibility = Visibility.Collapsed;
            nameHost.Children.Add(edit);
            edit.Focus();
            edit.SelectAll();
        };

        return Card(dock);
    }

    void AttachInlineConfirm(Button button, Action enterConfirm, Action reset, Func<Task> confirmed)
    {
        bool armed = false;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _timers.Add(timer);

        void Disarm()
        {
            timer.Stop();
            if (!armed) return;
            armed = false;
            reset();
        }

        timer.Tick += (_, _) => Disarm();
        button.Click += (_, _) =>
        {
            if (!armed)
            {
                armed = true;
                enterConfirm();
                timer.Stop();
                timer.Start();
            }
            else
            {
                Disarm();
                _ = confirmed();
            }
        };
    }

    void BuildQuiet()
    {
        Switch(Lang.T("Rahatsız etme"),
            Lang.T("Adada yeni olaylar kendiliğinden açılmaz; ses, parlaklık ve pil çalışmaya devam eder."),
            () => _settings.DoNotDisturb,
            v => GlassIsland.App.Dock.DockFlyout.SetDoNotDisturb(v),
            applyOnSet: false);

        Switch(Lang.T("Oyun modu"),
            Lang.T("Oyun öndeyken ada gizlenir, bildirimler susar. Zamanlayıcı ve hatırlatmalar yine görünür."),
            () => _settings.GameMode,
            v => _settings.GameMode = v);
    }

    void BuildAi()
    {
        ButtonRow(Lang.T("Claude Code kancaları"),
            Lang.T("İzin isteklerini, soruları ve oturum durumunu adada gösterir."),
            () => HookSetup.ClaudeInstalled(_settings.HookKey) ? Lang.T("Kaldır")
                : HookSetup.ClaudeNeedsUpdate(_settings.HookKey) ? Lang.T("Güncelle") : Lang.T("Kur"),
            () =>
            {
                bool installed = HookSetup.ClaudeInstalled(_settings.HookKey);
                HookSetup.ChangeClaude(_settings.HookKey, remove: installed);
                Reload();
            });

        ButtonRow(Lang.T("Codex izin kancası"),
            Lang.T("Codex izin isteklerini adada onaylamanı sağlar."),
            () => HookSetup.CodexInstalled(_settings.HookKey) ? Lang.T("Kaldır") : Lang.T("Kur"),
            () =>
            {
                bool installed = HookSetup.CodexInstalled(_settings.HookKey);
                HookSetup.ChangeCodex(_settings.HookKey, remove: installed);
                Reload();
            });
    }

    // ---------- Row Helpers ----------

    void Switch(string title, string? description, Func<bool> get, Action<bool> set,
        bool applyOnSet = true)
    {
        var toggle = new ToggleButton { Style = (Style)Resources["Switch"] };
        AutomationProperties.SetName(toggle, title);

        var card = Row(title, description, toggle);
        card.Cursor = Cursors.Hand;
        card.MouseEnter += (_, _) => card.Background = RowHoverBg;
        card.MouseLeave += (_, _) => card.Background = RowBg;

        void Commit(bool next)
        {
            if (_reloading) return;
            set(next);
            if (applyOnSet) _apply(_settings);
            Reload();
        }

        toggle.Click += (_, _) => Commit(toggle.IsChecked == true);
        card.MouseLeftButtonUp += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject src && IsInside(src, toggle)) return;
            bool next = !(toggle.IsChecked == true);
            toggle.IsChecked = next;
            Commit(next);
        };

        _refreshers.Add(() => toggle.IsChecked = get());

        Rows.Children.Add(card);
    }

    void Choice(string title, string? description, IEnumerable<(string Key, string Label)> options,
        Func<string> get, Action<string> set)
    {
        var group = "seg_" + Guid.NewGuid().ToString("N");
        var stack = new StackPanel { Orientation = Orientation.Horizontal };
        var buttons = new List<(string Key, RadioButton Button)>();

        foreach (var (key, label) in options)
        {
            var rb = new RadioButton
            {
                Style = (Style)Resources["SegmentOption"],
                GroupName = group,
                Content = label,
            };
            AutomationProperties.SetName(rb, $"{title}: {label}");
            rb.Click += (_, _) =>
            {
                if (_reloading) return;
                set(key);
                _apply(_settings);
                Reload();
            };
            buttons.Add((key, rb));
            stack.Children.Add(rb);
        }

        var track = new Border
        {
            Background = SegmentTrackBg,
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(3),
            Child = stack,
        };

        _refreshers.Add(() =>
        {
            var current = get();
            foreach (var (key, rb) in buttons)
                rb.IsChecked = string.Equals(current, key, StringComparison.OrdinalIgnoreCase);
        });

        Rows.Children.Add(Row(title, description, track));
    }

    void ButtonRow(string title, string? description, Func<string> buttonText, Action onClick, bool accent = false)
    {
        var btn = new Button
        {
            Style = (Style)Resources[accent ? "AccentButton" : "ActionButton"],
        };
        btn.Click += (_, _) => onClick();

        _refreshers.Add(() =>
        {
            var label = buttonText();
            btn.Content = label;
            AutomationProperties.SetName(btn, $"{title}: {label}");
        });

        Rows.Children.Add(Row(title, description, btn));
    }

    void ScreenRow()
    {
        var title = Lang.T("Adanın ekranı");
        var combo = new ComboBox { Style = (Style)Resources["DarkComboBox"] };
        AutomationProperties.SetName(combo, title);

        combo.SelectionChanged += (_, _) =>
        {
            if (_reloading || combo.SelectedItem is not ComboBoxItem { Tag: string key }) return;
            _settings.IslandScreen = key;
            Dispatcher.BeginInvoke(() => _apply(_settings)); // uygulama listeyi yeniden kurar; seçim olayı bitsin
        };

        _refreshers.Add(() =>
        {
            combo.Items.Clear();
            combo.Items.Add(new ComboBoxItem { Content = Lang.T("Ana ekran"), Tag = "" });
            foreach (var screen in Screen.AllScreens)
            {
                combo.Items.Add(new ComboBoxItem
                {
                    Content = $"{screen.DeviceName.TrimStart('\\', '.')} · {screen.Bounds.Width}×{screen.Bounds.Height}",
                    Tag = screen.DeviceName,
                });
            }

            int match = -1;
            for (int i = 0; i < combo.Items.Count; i++)
            {
                if (combo.Items[i] is ComboBoxItem { Tag: string tag }
                    && string.Equals(tag, _settings.IslandScreen, StringComparison.OrdinalIgnoreCase))
                {
                    match = i;
                    break;
                }
            }
            combo.SelectedIndex = match >= 0 ? match : 0;
        });

        Rows.Children.Add(Row(title, null, combo));
    }

    void AccentRow() => SwatchRow(
        Lang.T("Vurgu rengi"),
        IslandLook.Accents.Select(a => (a.Key, a.Name,
            (Brush)Frozen(Color.FromRgb((byte)a.Strong.R, (byte)a.Strong.G, (byte)a.Strong.B)), (Brush?)null)),
        () => IslandLook.Accent(_settings.Accent).Key,
        key =>
        {
            _settings.Accent = key;
            ApplyAccent();
        });

    void GlassColorRow() => SwatchRow(
        Lang.T("Cam rengi"),
        IslandLook.Glasses.Select(g => (g.Key, g.Name, GlassPaint.Swatch(g),
            g.Clear ? (Brush?)ClearSwatchBorder : g.Stops.Length == 0 ? (Brush?)SmokeSwatchBorder : null)),
        () => _settings.LightGlass ? null : IslandLook.Glass(_settings.GlassColor).Key,
        key =>
        {
            _settings.GlassColor = key;
            _settings.LightGlass = false;
        });

    void SwatchRow(string title, IEnumerable<(string Key, string Name, Brush Background, Brush? Border)> items,
        Func<string?> selected, Action<string> onPick)
    {
        var stack = new StackPanel { Orientation = Orientation.Horizontal };
        var buttons = new List<(string Key, Button Button)>();

        foreach (var (key, rawName, background, border) in items)
        {
            var name = Lang.T(rawName);
            var btn = new Button
            {
                Style = (Style)Resources["SwatchButton"],
                Background = background,
                ToolTip = name,
            };
            if (border != null)
            {
                btn.BorderBrush = border;
                btn.BorderThickness = new Thickness(1);
            }
            AutomationProperties.SetName(btn, $"{title}: {name}");
            btn.Click += (_, _) =>
            {
                if (_reloading) return;
                onPick(key);
                _apply(_settings);
                Reload();
            };
            buttons.Add((key, btn));
            stack.Children.Add(btn);
        }

        _refreshers.Add(() =>
        {
            var current = selected();
            foreach (var (key, btn) in buttons)
                btn.Tag = current != null && string.Equals(key, current, StringComparison.Ordinal) ? "selected" : null;
        });

        Rows.Children.Add(Row(title, null, stack));
    }

    static Border Card(FrameworkElement child) => new()
    {
        Background = RowBg,
        CornerRadius = new CornerRadius(12),
        Margin = new Thickness(0, 0, 0, 8),
        Padding = new Thickness(14, 12, 14, 12),
        Child = child,
    };

    static Border Row(string title, string? description, FrameworkElement control) =>
        Card(RowHeader(title, description, control));

    static DockPanel RowHeader(string title, string? description, FrameworkElement control, bool bar = false)
    {
        var dock = new DockPanel { LastChildFill = true };

        control.VerticalAlignment = VerticalAlignment.Center;
        control.Margin = new Thickness(16, 0, 0, 0);
        DockPanel.SetDock(control, WpfDock.Right);
        dock.Children.Add(control);

        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = bar ? 14 : 13.5,
            FontWeight = bar ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = TextBrush,
            TextWrapping = TextWrapping.Wrap,
        });

        if (!string.IsNullOrEmpty(description))
        {
            left.Children.Add(new TextBlock
            {
                Text = description,
                FontSize = 12,
                Opacity = 0.65,
                Foreground = TextBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0),
            });
        }

        dock.Children.Add(left);

        return dock;
    }

    // ---------- Window Events & Utilities ----------

    void Close_Click(object sender, RoutedEventArgs e) => Close();

    void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        if (_cancelRename != null)
        {
            _cancelRename();
            e.Handled = true;
            return;
        }
        if (Keyboard.FocusedElement is DependencyObject focused && IsInsideOpenCombo(focused))
            return;
        e.Handled = true;
        Close();
    }

    void StopTimers()
    {
        foreach (var timer in _timers) timer.Stop();
        _timers.Clear();
    }

    static DependencyObject? ParentOf(DependencyObject d) =>
        d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);

    static bool IsInside(DependencyObject? source, DependencyObject target)
    {
        while (source != null)
        {
            if (ReferenceEquals(source, target)) return true;
            source = ParentOf(source);
        }
        return false;
    }

    static bool IsInsideOpenCombo(DependencyObject? source)
    {
        while (source != null)
        {
            if (source is ComboBox { IsDropDownOpen: true }) return true;
            if (source is ComboBoxItem item && ItemsControl.ItemsControlFromItemContainer(item) is ComboBox { IsDropDownOpen: true })
                return true;
            source = ParentOf(source);
        }
        return false;
    }

    static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
