using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using GlassIsland.App.Dock;
using GlassIsland.Core;

namespace GlassIsland.App;

public partial class DockWindow
{
    nint _monitor;
    DockTileVisual? _previewTile, _pressed;
    WindowPreviewPopup? _preview;
    readonly DispatcherTimer _previewTimer = new();
    Point _origin;
    bool _dragging;
    int _dropIndex = -1;

    internal void SetMonitor(nint monitor)
    {
        if (_monitor == monitor) return;
        _monitor = monitor;
        CancelInteractions();
        if (IsEffectivelyVisible)
        {
            RefreshStatus(false, false);
            RefreshItems(false);
        }
    }

    void AttachInteractions(DockTileVisual tile)
    {
        var button = tile.TileButton;
        button.RenderTransform = new TranslateTransform();
        button.MouseEnter += (_, _) =>
        {
            if (_pressed != null || !tile.Item.Running || ItemContextPopup.IsOpen) return;
            if (_previewTile == tile && _preview is { IsOpen: true }) _previewTimer.Stop();
            else
            {
                ClosePreview();
                _previewTile = tile;
                SchedulePreview(450);
            }
        };
        button.MouseLeave += (_, _) =>
        {
            if (_previewTile != tile) return;
            if (_preview == null) ClosePreview();
            else SchedulePreview(300);
        };
        button.PreviewMouseDown += (_, e) =>
        {
            ClosePreview();
            if (e.ChangedButton != MouseButton.Left || !_backend.CanTogglePin(tile.Item)) return;
            _pressed = tile;
            _origin = e.GetPosition(AppsPanel);
        };
        // Button sol tuş basılıyken fareyi zaten yakalar.
        button.PreviewMouseMove += (_, e) =>
        {
            if (_pressed != tile || e.LeftButton != MouseButtonState.Pressed || !button.IsMouseCaptured) return;
            var delta = e.GetPosition(AppsPanel) - _origin;
            if (!_dragging && delta.Length < 6) return;
            if (!_dragging)
            {
                _dragging = true;
                ClosePreview();
                CloseContextMenu();
                ToolTipService.SetIsEnabled(button, false);
                Panel.SetZIndex(button, 2);
                AnimateTileIcon(tile, 1.12, -4, PressAnimDuration);
            }
            var offset = (TranslateTransform)button.RenderTransform;
            offset.X = delta.X;
            offset.Y = Math.Clamp(delta.Y, -HoverOverflow + 6, 3);
            ShowHoverBand(button);
            int from = _orderedTiles.IndexOf(tile);
            var (start, pins) = DragGroup(tile);
            int to = DropIndex(from, start, delta.X);
            if (tile.Item.Pinned) to = Math.Min(to, start + Math.Max(0, pins - 1));
            else if (to > start + pins) to = -1;
            if (_dropIndex == to) return;
            _dropIndex = to;
            for (int i = 0; i < _orderedTiles.Count; i++)
            {
                if (i == from) continue;
                int shift = to < 0 ? 0 : i >= to && i < from ? 1 : i > from && i <= to ? -1 : 0;
                var transform = (TranslateTransform)_orderedTiles[i].TileButton.RenderTransform;
                transform.BeginAnimation(TranslateTransform.XProperty,
                    new DoubleAnimation(shift * (button.Width + TileGap), HoverAnimDuration) { EasingFunction = EaseOut });
            }
        };
        button.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (_pressed != tile) return;
            if (!_dragging) { _pressed = null; return; }
            e.Handled = true;
            var p = e.GetPosition(AppsPanel);
            FinishDrag(p.X >= 0 && p.X <= AppsPanel.ActualWidth && p.Y >= -HoverOverflow && p.Y <= TileHeight);
        };
        button.LostMouseCapture += (_, _) => { if (_pressed == tile) FinishDrag(false); };
    }

    // Çentikte çalışanlar ve yalnızca sabitlenmiş olanlar ayrı gruplardır; sürükleme kendi grubunda kalır.
    bool SameGroup(DockTileVisual a, DockTileVisual b) => _dividerIndex < 0 || a.Item.Running == b.Item.Running;

    (int Start, int Pins) DragGroup(DockTileVisual tile) =>
        (_orderedTiles.FindIndex(t => SameGroup(t, tile)), _orderedTiles.Count(t => t.Item.Pinned && SameGroup(t, tile)));

    /// <summary>Sürüklenen karonun ön kenarı bir komşunun ortasını geçince onun yerine geçer.</summary>
    int DropIndex(int from, int start, double delta)
    {
        int to = from;
        double passed = 0;
        for (int i = from + Math.Sign(delta); i >= start && i < _orderedTiles.Count && SameGroup(_orderedTiles[i], _orderedTiles[from]); i += Math.Sign(delta))
        {
            double width = _orderedTiles[i].TileButton.Width + TileGap;
            if (delta == 0 || Math.Abs(delta) < passed + width / 2) break;
            passed += width;
            to = i;
        }
        return to;
    }

    int PinIndex(DockTileVisual tile, int index)
    {
        var pins = SafeGetItems().Where(i => i.Pinned && i.Id != tile.Id).Select(i => i.Id).ToArray();
        var group = _orderedTiles.Where(t => t != tile && t.Item.Pinned && SameGroup(t, tile)).Select(t => t.Id).ToArray();
        return DockLook.PinIndex(pins, group, index - DragGroup(tile).Start);
    }

    void FinishDrag(bool commit)
    {
        var tile = _pressed;
        _pressed = null;
        if (tile == null || !_dragging) return;
        _dragging = false;
        int index = _dropIndex;
        _dropIndex = -1;
        if (tile.TileButton.IsMouseCaptured) tile.TileButton.ReleaseMouseCapture();
        ToolTipService.SetIsEnabled(tile.TileButton, true);
        foreach (var t in _orderedTiles)
        {
            var transform = (TranslateTransform)t.TileButton.RenderTransform;
            transform.BeginAnimation(TranslateTransform.XProperty, null);
            transform.X = transform.Y = 0;
            Panel.SetZIndex(t.TileButton, 0);
            AnimateTileIcon(t, 1, 0, HoverAnimDuration);
        }
        HideHoverBandSoon();
        if (commit && index >= 0 && (!tile.Item.Pinned || index != _orderedTiles.IndexOf(tile)))
        {
            if (_backend.MovePin(tile.Item, PinIndex(tile, index)))
            {
                _orderedTiles.Remove(tile);
                _orderedTiles.Insert(index, tile);
                AppsPanel.Children.Remove(tile.TileButton);
                AppsPanel.Children.Insert(_dividerIndex >= 0 && index >= _dividerIndex ? index + 1 : index, tile.TileButton);
                return;
            }
            MessageBox.Show("Sabitlenen uygulamalar kaydedilemedi.", "GlassIsland", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        RefreshItems(true);
    }

    void CancelInteractions()
    {
        ClosePreview();
        FinishDrag(false);
    }

    void SchedulePreview(int milliseconds)
    {
        _previewTimer.Stop();
        _previewTimer.Interval = TimeSpan.FromMilliseconds(milliseconds);
        _previewTimer.Start();
    }

    void PreviewTick(object? sender, EventArgs e)
    {
        _previewTimer.Stop();
        if (_preview is { IsOpen: true })
        {
            if (!_preview.Child.IsMouseOver && _previewTile?.TileButton.IsMouseOver != true) ClosePreview();
            return;
        }
        if (_previewTile is not { } tile || !tile.TileButton.IsMouseOver || _pressed != null ||
            LightDismiss.AnyOpen || !IsEffectivelyVisible) { ClosePreview(); return; }
        var windows = _backend.Windows(tile.Item, _monitor);
        if (windows.Count == 0) { ClosePreview(); return; }
        var popup = _preview = new WindowPreviewPopup(tile.TileButton, windows, GetCanvasWidth());
        popup.Child.MouseEnter += (_, _) => _previewTimer.Stop();
        popup.Child.MouseLeave += (_, _) => SchedulePreview(300);
        popup.Closed += (_, _) => { if (_preview == popup) ClosePreview(); };
        popup.IsOpen = true;
    }

    void ClosePreview()
    {
        _previewTimer.Stop();
        _previewTile = null;
        var popup = _preview;
        _preview = null;
        if (popup != null) popup.IsOpen = false;
    }
}
