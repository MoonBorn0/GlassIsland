using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using UserControl = System.Windows.Controls.UserControl;

namespace GlassIsland.App.Notch;

/// <summary>
/// Ada sayfalarındaki yazı kutusu. Ada penceresi normalde klavye odağı almaz: kutuya tıklanınca pencere
/// <see cref="EditRequested"/> ile odağı alır, Esc'de <see cref="EditEnded"/> ile geri verir.
/// </summary>
internal partial class EditBox : UserControl
{
    public static readonly RoutedEvent EditRequested =
        EventManager.RegisterRoutedEvent("EditRequested", RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(EditBox));
    public static readonly RoutedEvent EditEnded =
        EventManager.RegisterRoutedEvent("EditEnded", RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(EditBox));

    public EditBox() => InitializeComponent();

    /// <summary>Enter'a basıldı; true dönerse metin kabul edilmiştir ve kutu boşalır.</summary>
    public Func<string, bool>? Submit { get; set; }

    /// <summary>Boşken görünen açıklama.</summary>
    public string Placeholder { get => (string)GetValue(PlaceholderProperty); set => SetValue(PlaceholderProperty, value); }
    public static readonly DependencyProperty PlaceholderProperty = DependencyProperty.Register(nameof(Placeholder), typeof(string), typeof(EditBox),
        new PropertyMetadata("", (box, e) => ((EditBox)box).Hint.Text = (string)e.NewValue));

    public void FocusInput() => Keyboard.Focus(Input);
    public void Clear() => Input.Clear();

    void Input_Down(object sender, MouseButtonEventArgs e) => RaiseEvent(new RoutedEventArgs(EditRequested, this));

    void Input_Changed(object sender, TextChangedEventArgs e) =>
        Hint.Visibility = Input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

    // Esc yazıyı silmez; kutuya dönünce kaldığı yerden sürer.
    void Input_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) RaiseEvent(new RoutedEventArgs(EditEnded, this));
        else if (e.Key == Key.Enter)
        {
            if (Submit?.Invoke(Input.Text) == true) Input.Clear();
        }
        else return;
        e.Handled = true;
    }
}
