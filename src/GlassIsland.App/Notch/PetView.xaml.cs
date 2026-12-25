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
    enum StrollPhase { None, Out, Pause, Back }
    StrollPhase _stroll;
    double _target;
    internal Func<double>? Room { get; set; }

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
        if (!IsVisible || _still) CancelStroll();
        Walk(false);
        Flap(false);
        Hop.BeginAnimation(TranslateTransform.YProperty, null);
        Squash.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        Tilt.BeginAnimation(RotateTransform.AngleProperty, null);
        KnifeArm.BeginAnimation(RotateTransform.AngleProperty, null);
    }

    void Update()
    {
        if (_still || !IsVisible) CancelStroll();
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

    internal void KeepWithin(double room)
    {
        if (_stroll != StrollPhase.None && _stroll != StrollPhase.Back
            && (Math.Sign(_target) != Math.Sign(room) || Math.Abs(_target) > Math.Abs(room))) GoHome();
    }

    internal void GoHome()
    {
        if (_stroll is StrollPhase.None or StrollPhase.Back) return;
        StartBack(quick: true);
    }

    void CancelStroll()
    {
        if (_stroll == StrollPhase.None) return;
        _stroll = StrollPhase.None;
        Stroll.BeginAnimation(TranslateTransform.XProperty, null);
        Stroll.X = 0;
        if (_auto) Face(true);
    }

    void StartBack(bool quick = false)
    {
        _stroll = StrollPhase.Back;
        Walk(true);
        double from = Stroll.X;
        Face(from < 0);
        int ms = quick ? 250 : Math.Max(1, (int)(Math.Abs(from) / 16 * 1000));
        AnimateStroll(from, 0, ms);
        Wait(ms);
    }

    void AnimateStroll(double from, double to, int ms)
    {
        Stroll.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        });
    }

    void Act()
    {
        _timer.Stop();
        if (_stroll != StrollPhase.None)
        {
            if (_stroll == StrollPhase.Out)
            {
                Stroll.X = _target;
                Stroll.BeginAnimation(TranslateTransform.XProperty, null);
                Walk(false);
                _stroll = StrollPhase.Pause;
                Wait(_random.Next(800, 2501));
            }
            else if (_stroll == StrollPhase.Pause) StartBack();
            else
            {
                Stroll.X = 0;
                Stroll.BeginAnimation(TranslateTransform.XProperty, null);
                Walk(false);
                Face(true);
                _stroll = StrollPhase.None;
                Wait(_random.Next(2500, 6000));
            }
            return;
        }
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
        else
        {
            int roll = _random.Next(9);
            if (roll < 2)
            {
                double room = Math.Clamp(Room?.Invoke() ?? 0, -40, 40);
                if (Math.Abs(room) < 8) { Blink(); return; }
                _target = room * (0.5 + _random.NextDouble() * 0.5);
                _stroll = StrollPhase.Out;
                Face(_target > 0);
                Walk(true);
                int ms = Math.Max(1, (int)(Math.Abs(_target) / 16 * 1000));
                AnimateStroll(0, _target, ms);
                Wait(ms);
                return;
            }
            switch (roll - 2)
            {
                case 0: Jump(); break;
                case 1: Peck(); break;
                case 2 or 3: Gaze.X = _random.Next(-1, 2) * 0.9; break;
                default: Blink(); return;
            }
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
