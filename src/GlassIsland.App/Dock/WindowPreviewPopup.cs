using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using GlassIsland.App.Native;

namespace GlassIsland.App.Dock;

internal sealed class WindowPreviewPopup : Popup
{
    readonly IReadOnlyList<nint> _windows;
    readonly List<nint> _thumbnails = new();
    readonly StackPanel _cards = new() { Orientation = Orientation.Horizontal };
    readonly Border _frame;
    readonly int _capacity;
    int _first;

    internal WindowPreviewPopup(Button anchor, IReadOnlyList<nint> windows, double screenWidth)
    {
        _windows = windows;
        _capacity = Math.Max(1, (int)((screenWidth - 112) / 212));
        PlacementTarget = anchor;
        Placement = PlacementMode.Top;
        VerticalOffset = -21;
        // DWM hedefi katmanlı pencere olmamalı. Yuvarlak köşeleri HWND bölgesiyle ver.
        AllowsTransparency = false;
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        bool paged = windows.Count > _capacity;
        if (paged) row.Children.Add(ActionButton("‹", () => Page(-1)));
        row.Children.Add(_cards);
        if (paged) row.Children.Add(ActionButton("›", () => Page(1)));
        Child = _frame = new Border
        {
            Background = new LinearGradientBrush(Color.FromRgb(40, 42, 51), Color.FromRgb(15, 16, 22), 90),
            BorderBrush = new SolidColorBrush(Color.FromArgb(62, 255, 255, 255)),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(15),
            Padding = new Thickness(6), Child = row
        };
        LightDismiss.Attach(this);
        Opened += (_, _) => RenderThumbnails();
        Closed += (_, _) => Release();
        Page(0);
    }

    internal bool Matches(IReadOnlyList<nint> windows) => _windows.ToHashSet().SetEquals(windows);

    static Button ActionButton(string text, Action action)
    {
        var button = new Button
        {
            Content = text, Width = 26, Height = 26, FontSize = 17, Cursor = Cursors.Hand,
            Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            Foreground = Brushes.White, Focusable = false
        };
        button.Click += (_, _) => action();
        return button;
    }

    void Page(int direction)
    {
        Release();
        _first += direction * _capacity;
        if (_first < 0) _first = (_windows.Count - 1) / _capacity * _capacity;
        if (_first >= _windows.Count) _first = 0;
        _cards.Children.Clear();
        foreach (var hwnd in _windows.Skip(_first).Take(_capacity))
        {
            var card = new StackPanel { Width = 200, Margin = new Thickness(6), Tag = hwnd };
            var image = new Border
            {
                Height = 120, Background = Brushes.Black, Cursor = Cursors.Hand,
                Child = new TextBlock { Text = "Önizleme yok", Foreground = Brushes.Gray,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            image.MouseLeftButtonUp += (_, _) => { IsOpen = false; Win32.FocusWindow(hwnd); };
            card.Children.Add(image);
            var caption = new DockPanel { Margin = new Thickness(0, 5, 0, 0) };
            var close = ActionButton("×", () =>
            {
                if (Win32.IsWindow(hwnd)) PostMessage(hwnd, 0x10, 0, 0);
                IsOpen = false;
            });
            DockPanel.SetDock(close, System.Windows.Controls.Dock.Right);
            caption.Children.Add(close);
            var title = new StringBuilder(512);
            Win32.GetWindowText(hwnd, title, title.Capacity);
            caption.Children.Add(new TextBlock
            {
                Text = title.ToString(), TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = Brushes.WhiteSmoke, VerticalAlignment = VerticalAlignment.Center
            });
            card.Children.Add(caption);
            _cards.Children.Add(card);
        }
        if (IsOpen) RenderThumbnails();
    }

    void RenderThumbnails()
    {
        _frame.UpdateLayout();
        if (PresentationSource.FromVisual(_frame) is not HwndSource source) return;
        var scale = source.CompositionTarget.TransformToDevice;
        Glass.SetRoundRegion(source.Handle, 0, 0, (int)Math.Ceiling(_frame.ActualWidth * scale.M11),
            (int)Math.Ceiling(_frame.ActualHeight * scale.M22), (int)(15 * scale.M11));
        foreach (StackPanel card in _cards.Children)
        {
            var image = (Border)card.Children[0];
            if (DwmRegisterThumbnail(source.Handle, (nint)card.Tag, out var thumb) < 0) continue;
            _thumbnails.Add(thumb);
            if (DwmQueryThumbnailSourceSize(thumb, out var size) < 0 || size.X <= 0 || size.Y <= 0) continue;
            var origin = scale.Transform(image.TranslatePoint(new Point(), _frame));
            double w = image.ActualWidth * scale.M11, h = image.ActualHeight * scale.M22;
            double ratio = Math.Min(w / size.X, h / size.Y);
            double dx = (w - size.X * ratio) / 2, dy = (h - size.Y * ratio) / 2;
            var props = new ThumbnailProperties
            {
                Flags = 1 | 8, Visible = 1,
                Destination = new Win32.RECT
                {
                    Left = (int)Math.Round(origin.X + dx), Top = (int)Math.Round(origin.Y + dy),
                    Right = (int)Math.Round(origin.X + w - dx), Bottom = (int)Math.Round(origin.Y + h - dy)
                }
            };
            if (DwmUpdateThumbnailProperties(thumb, ref props) >= 0) image.Child = null;
        }
    }

    void Release()
    {
        foreach (var thumb in _thumbnails) DwmUnregisterThumbnail(thumb);
        _thumbnails.Clear();
    }

    // dwmapi.h bir baytlık hizalama kullanır. BOOL alanları dört bayttır.
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct ThumbnailProperties
    {
        public uint Flags;
        public Win32.RECT Destination, Source;
        public byte Opacity;
        public int Visible, ClientOnly;
    }

    [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(nint target, nint window, out nint thumbnail);
    [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(nint thumbnail, out System.Drawing.Point size);
    [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(nint thumbnail, ref ThumbnailProperties properties);
    [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(nint thumbnail);
    [DllImport("user32.dll")] static extern bool PostMessage(nint hwnd, uint msg, nint wParam, nint lParam);
}
