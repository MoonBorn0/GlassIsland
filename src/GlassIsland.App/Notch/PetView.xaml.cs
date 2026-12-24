using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using UserControl = System.Windows.Controls.UserControl;

namespace GlassIsland.App.Notch;

/// <summary>
/// Adada oturan ya da gezen küçük civciv: göz kırpar, etrafa bakar, gagalar, zıplar. Rahatsız Etmeyin açıkken uyur.
/// </summary>
internal partial class PetView : UserControl
{
    readonly DispatcherTimer _timer = new();
    readonly Random _random = new();
    bool _still, _closed, _auto = true, _walking, _flapping;

    public PetView()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => Act();
        IsVisibleChanged += (_, _) => Update();
    }

    public bool Still
    {
        get => _still;
        set
        {
            if (_still == value) return;
            _still = value;
            Update();
        }
    }

    /// <summary>Kapalıyken kendi zamanlayıcısı yalnızca göz kırpar; diğer hareketleri gezinme katmanı yönetir.</summary>
    public bool Auto
    {
        get => _auto;
        set
        {
            if (_auto == value) return;
            _auto = value;
            if (!_auto) Gaze.X = 0;
            Update();
        }
    }

    public void Face(bool right) => Flip.ScaleX = right ? 1 : -1;

    public void Walk(bool on)
    {
        if (_walking == on) return;
        _walking = on;
        if (on)
        {
            LeftFoot.BeginAnimation(TranslateTransform.YProperty, StepTrack((0, 0), (100, -1.8), (200, 0), (400, 0)));
            RightFoot.BeginAnimation(TranslateTransform.YProperty, StepTrack((0, 0), (200, 0), (300, -1.8), (400, 0)));
            LeftFoot.BeginAnimation(TranslateTransform.XProperty, StepTrack((0, -0.5), (120, 0.7), (220, 0.7), (400, -0.5)));
            RightFoot.BeginAnimation(TranslateTransform.XProperty, StepTrack((0, 0.7), (200, -0.5), (320, 0.7), (400, 0.7)));
            var bob = new DoubleAnimation(0, -1, TimeSpan.FromMilliseconds(100))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
            };
            Bob.BeginAnimation(TranslateTransform.YProperty, bob);
        }
        else
        {
            LeftFoot.BeginAnimation(TranslateTransform.YProperty, null);
            RightFoot.BeginAnimation(TranslateTransform.YProperty, null);
            LeftFoot.BeginAnimation(TranslateTransform.XProperty, null);
            RightFoot.BeginAnimation(TranslateTransform.XProperty, null);
            Bob.BeginAnimation(TranslateTransform.YProperty, null);
        }
    }

    public void Flap(bool on)
    {
        if (_flapping == on) return;
        _flapping = on;
        if (on)
        {
            var flap = new DoubleAnimation(0, -55, TimeSpan.FromMilliseconds(120))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            };
            Wing.BeginAnimation(RotateTransform.AngleProperty, flap);
            var knifeFlap = new DoubleAnimation(0, 8, TimeSpan.FromMilliseconds(120))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            };
            KnifeArm.BeginAnimation(RotateTransform.AngleProperty, knifeFlap);
        }
        else
        {
            Wing.BeginAnimation(RotateTransform.AngleProperty, null);
            KnifeArm.BeginAnimation(RotateTransform.AngleProperty, null);
        }
    }

    public void Peck()
    {
        var peck = new DoubleAnimation(0, 18, TimeSpan.FromMilliseconds(140))
        {
            AutoReverse = true,
            RepeatBehavior = new RepeatBehavior(2),
            FillBehavior = FillBehavior.Stop,
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut },
        };
        Tilt.BeginAnimation(RotateTransform.AngleProperty, peck);
        // Minik zararsız doğrama salınımı
        var chop = new DoubleAnimation(0, 18, TimeSpan.FromMilliseconds(140))
        {
            AutoReverse = true,
            RepeatBehavior = new RepeatBehavior(2),
            FillBehavior = FillBehavior.Stop,
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut },
        };
        KnifeArm.BeginAnimation(RotateTransform.AngleProperty, chop);
    }

    /// <summary>Uçarken gittiği yöne hafifçe eğilir; sola bakışta <see cref="Flip"/> zaten aynalar.</summary>
    internal void Lean(int milliseconds)
    {
        var lean = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(milliseconds), FillBehavior = FillBehavior.Stop };
        lean.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        lean.KeyFrames.Add(new LinearDoubleKeyFrame(6, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(Math.Min(200, milliseconds / 3)))));
        lean.KeyFrames.Add(new LinearDoubleKeyFrame(6, KeyTime.FromPercent(0.82)));
        lean.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
        Tilt.BeginAnimation(RotateTransform.AngleProperty, lean);
    }

    public void Land()
    {
        var squash = new DoubleAnimation(1, 0.84, TimeSpan.FromMilliseconds(100))
        {
            AutoReverse = true,
            FillBehavior = FillBehavior.Stop,
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        };
        Squash.BeginAnimation(ScaleTransform.ScaleYProperty, squash);
        var settle = new DoubleAnimation(0, -25, TimeSpan.FromMilliseconds(150))
        {
            AutoReverse = true,
            RepeatBehavior = new RepeatBehavior(2),
            FillBehavior = FillBehavior.Stop,
        };
        Wing.BeginAnimation(RotateTransform.AngleProperty, settle);
    }

    internal void Blink()
    {
        if (_still || !IsVisible) return;
        _closed = true;
        Eyes(open: false);
        Wait(130);
    }

    internal void Crouch(int milliseconds)
    {
        var anim = new DoubleAnimation(1, 0.78, TimeSpan.FromMilliseconds(milliseconds))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        };
        Squash.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
    }

    internal void Uncrouch() => Squash.BeginAnimation(ScaleTransform.ScaleYProperty, null);

    internal void ClearMotion()
    {
        Walk(false);
        Flap(false);
        Hop.BeginAnimation(TranslateTransform.YProperty, null);
        Squash.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        Tilt.BeginAnimation(RotateTransform.AngleProperty, null);
        KnifeArm.BeginAnimation(RotateTransform.AngleProperty, null);
    }

    void Update()
    {
        _closed = false;
        Eyes(open: !_still);
        Gaze.X = 0;
        _timer.Stop();
        if (_still || !IsVisible)
        {
            ClearMotion();
            return;
        }
        Wait(_random.Next(2500, 6000));
    }

    void Wait(int milliseconds)
    {
        _timer.Stop();
        _timer.Interval = TimeSpan.FromMilliseconds(milliseconds);
        _timer.Start();
    }

    void Act()
    {
        _timer.Stop();
        if (_closed)
        {
            _closed = false;
            Eyes(open: true);
        }
        else if (!_auto)
        {
            Blink();
            return;
        }
        else switch (_random.Next(7))
        {
            case 0: Jump(); break;
            case 1: Peck(); break;
            case 2 or 3: Gaze.X = _random.Next(-1, 2) * 0.9; break;
            default:
                Blink();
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
        var up = new DoubleAnimation(0, -3, TimeSpan.FromMilliseconds(160))
        {
            AutoReverse = true,
            FillBehavior = FillBehavior.Stop,
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        };
        var squash = new DoubleAnimation(1, 0.86, TimeSpan.FromMilliseconds(110))
        {
            AutoReverse = true,
            BeginTime = TimeSpan.FromMilliseconds(300),
            FillBehavior = FillBehavior.Stop,
        };
        Hop.BeginAnimation(TranslateTransform.YProperty, up);
        Squash.BeginAnimation(ScaleTransform.ScaleYProperty, squash);
    }

    static DoubleAnimationUsingKeyFrames StepTrack(params (int Ms, double Value)[] points)
    {
        var anim = new DoubleAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromMilliseconds(400),
            RepeatBehavior = RepeatBehavior.Forever,
        };
        foreach (var (ms, value) in points)
            anim.KeyFrames.Add(new LinearDoubleKeyFrame(value, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms))));
        return anim;
    }
}
