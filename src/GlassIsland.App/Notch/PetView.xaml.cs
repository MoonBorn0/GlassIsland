using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using UserControl = System.Windows.Controls.UserControl;

namespace GlassIsland.App.Notch;

/// <summary>
/// Boştaki adada oturan küçük filiz: arada bir göz kırpar, etrafa bakar, zıplar. Rahatsız Etmeyin açıkken kıpırdamadan uyur.
/// Sürekli animasyon yok; birkaç saniyede bir kısa hareket.
/// </summary>
internal partial class PetView : UserControl
{
    readonly DispatcherTimer _timer = new();
    readonly Random _random = new();
    bool _still, _closed;

    public PetView()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => Act();
        IsVisibleChanged += (_, _) => Update();
    }

    public bool Still
    {
        set
        {
            if (_still == value) return;
            _still = value;
            Update();
        }
    }

    void Update()
    {
        _closed = false;
        Eyes(open: !_still);
        Gaze.X = 0;
        _timer.IsEnabled = false;
        if (!_still && IsVisible) Wait(_random.Next(2500, 6000));
    }

    void Wait(int milliseconds)
    {
        _timer.Interval = TimeSpan.FromMilliseconds(milliseconds);
        _timer.Start();
    }

    void Act()
    {
        if (_closed)
        {
            _closed = false;
            Eyes(open: true);
        }
        else switch (_random.Next(6))
        {
            case 0: Jump(); break;
            case 1 or 2: Gaze.X = _random.Next(-1, 2) * 1.4; break;
            default:
                _closed = true;
                Eyes(open: false);
                Wait(130);
                return;
        }
        Wait(_random.Next(2500, 6000));
    }

    void Eyes(bool open)
    {
        Awake.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        Asleep.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
    }

    void Jump()
    {
        var up = new DoubleAnimation(0, -3, TimeSpan.FromMilliseconds(160)) { AutoReverse = true, EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
        var squash = new DoubleAnimation(1, 0.86, TimeSpan.FromMilliseconds(110)) { AutoReverse = true, BeginTime = TimeSpan.FromMilliseconds(300) };
        Hop.BeginAnimation(TranslateTransform.YProperty, up);
        Squash.BeginAnimation(ScaleTransform.ScaleYProperty, squash);
    }
}
