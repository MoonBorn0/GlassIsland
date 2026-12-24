using System.Windows;
using System.Windows.Media;
using UserControl = System.Windows.Controls.UserControl;

namespace GlassIsland.App.Notch;

/// <summary>Kapalı adada dönen küçük plak; dönüşü dışarıdaki ortak RotateTransform sürer.</summary>
internal partial class MiniDisc : UserControl
{
    public MiniDisc() => InitializeComponent();

    public Brush? Art
    {
        set
        {
            ArtEllipse.Fill = value;
            ArtEllipse.Visibility = value != null ? Visibility.Visible : Visibility.Collapsed;
            Fallback.Visibility = value == null ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    public RotateTransform Spin
    {
        set => Disc.RenderTransform = value;
    }
}
