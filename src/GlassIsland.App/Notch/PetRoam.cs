using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using GlassIsland.Core;

namespace GlassIsland.App.Notch;

/// <summary>Açık sayfalı panelde süzülen, yürüyen, gagalayan ve bölgeler arası zıplayan civciv katmanı.</summary>
internal sealed class PetRoam : Canvas
{
    const double PetSize = 24, FloorPad = 3, WalkSpeed = 42, JumpRise = 46, Sway = 6;

    enum Phase { Idle, GlideIn, Ground, Walk, Crouch, Rise, FloatDown, NoZone }

    readonly PetView _pet = new() { Auto = false };
    readonly TranslateTransform _pos = new();
    readonly DispatcherTimer _timer = new();
    readonly Random _random = new();

    Phase _phase = Phase.Idle;
    bool _still;
    double _height;
    IReadOnlyList<(double Left, double Right)> _zones = Array.Empty<(double, double)>();
    int _zoneIndex, _stepsInZone, _jumpTargetZone;
    double _x, _y, _jumpTargetX;

    public PetRoam()
    {
        IsHitTestVisible = false;
        ClipToBounds = false;
        Visibility = Visibility.Collapsed;
        _pet.RenderTransform = _pos;
        Children.Add(_pet);
        _timer.Tick += (_, _) => OnStep();
        IsVisibleChanged += (_, _) => { if (!IsVisible) Stop(); };
    }

    double FloorY => Math.Max(4, _height - PetSize - FloorPad);

    public bool Still
    {
        set
        {
            if (_still == value) return;
            _still = value;
            _pet.Still = value;
            if (_phase is Phase.Idle or Phase.NoZone) return;
            if (_still) SleepOnFloor();
            else Wait(350);
        }
    }

    public void Start(double width, double height, double tabsWidth)
    {
        _timer.Stop();
        _pet.ClearMotion();
        _pos.BeginAnimation(TranslateTransform.XProperty, null);
        _pos.BeginAnimation(TranslateTransform.YProperty, null);
        BeginAnimation(OpacityProperty, null);

        _height = height;
        _zones = PetPath.Ground(width, tabsWidth);
        _stepsInZone = 0;

        if (_zones.Count == 0)
        {
            _phase = Phase.NoZone;
            Opacity = 0;
            Visibility = Visibility.Visible;
            return;
        }

        Opacity = 1;
        Visibility = Visibility.Visible;

        if (_still)
        {
            SleepOnFloor();
            return;
        }

        // Üst ortadan kanat çırparak rastgele bölgeye süzülür.
        double startX = (width - PetSize) / 2;
        const double startY = 4;
        _zoneIndex = _random.Next(_zones.Count);
        double targetX = RandomX(_zones[_zoneIndex]);
        double targetY = FloorY;

        Snap(startX, startY);
        _pet.Face(targetX >= startX);
        _pet.Flap(true);
        AnimateGlide(startX, startY, targetX, targetY, 1100);
        _x = targetX;
        _y = targetY;
        _phase = Phase.GlideIn;
        Wait(1100);
    }

    public void Resize(double width, double height, double tabsWidth)
    {
        if (_phase == Phase.Idle) return;

        _height = height;
        _zones = PetPath.Ground(width, tabsWidth);

        if (_zones.Count == 0)
        {
            if (_phase != Phase.NoZone) FadeOutNoZone();
            return;
        }

        if (_phase == Phase.NoZone)
        {
            Start(width, height, tabsWidth);
            return;
        }

        if (_still)
        {
            _zoneIndex = 0;
            double targetX = Math.Clamp(_pos.X, _zones[0].Left, _zones[0].Right);
            SlideTo(_pos.X, _pos.Y, targetX, FloorY, 250);
            return;
        }

        if (_phase is Phase.Ground or Phase.Walk or Phase.Crouch)
        {
            double curX = _pos.X, curY = _pos.Y;
            _zoneIndex = NearestZone(curX);
            double targetX = Math.Clamp(curX, _zones[_zoneIndex].Left, _zones[_zoneIndex].Right);
            double targetY = FloorY;
            bool walkStillValid = _phase == Phase.Walk
                && _x >= _zones[_zoneIndex].Left && _x <= _zones[_zoneIndex].Right;
            if (Math.Abs(targetX - curX) <= 0.5 && Math.Abs(targetY - curY) <= 0.5 && (_phase != Phase.Walk || walkStillValid))
                return;

            _timer.Stop();
            _pet.Walk(false);
            _pet.Uncrouch();
            if (Math.Abs(targetX - curX) > 1) _pet.Face(targetX >= curX);
            SlideTo(curX, curY, targetX, targetY, 250);
            _phase = Phase.Walk;
            Wait(250);
            return;
        }

        if (_phase == Phase.Rise)
        {
            _jumpTargetZone = Math.Min(_jumpTargetZone, _zones.Count - 1);
            _jumpTargetX = Math.Clamp(_jumpTargetX, _zones[_jumpTargetZone].Left, _zones[_jumpTargetZone].Right);
            return;
        }

        // Havadayken yeni zemine ve geçerli yatay hedefe yönel.
        double airX = _pos.X, airY = _pos.Y;
        _zoneIndex = NearestZone(_x);
        double landX = Math.Clamp(_x, _zones[_zoneIndex].Left, _zones[_zoneIndex].Right);
        double landY = FloorY;
        double span = Math.Max(1, landY - 4);
        int ms = Math.Clamp((int)Math.Round(Math.Abs(landY - airY) / span * 1000), 250, 1000);
        _pet.Face(landX >= airX);
        AnimateGlide(airX, airY, landX, landY, ms);
        _x = landX;
        _y = landY;
        Wait(ms);
    }

    public void Stop()
    {
        _timer.Stop();
        if (_phase == Phase.Idle && Visibility == Visibility.Collapsed) return;
        _phase = Phase.Idle;
        _pet.ClearMotion();
        _pos.BeginAnimation(TranslateTransform.XProperty, null);
        _pos.BeginAnimation(TranslateTransform.YProperty, null);
        BeginAnimation(OpacityProperty, null);
        Opacity = 1;
        if (Visibility != Visibility.Collapsed)
            Visibility = Visibility.Collapsed;
    }

    void OnStep()
    {
        _timer.Stop();
        if (_still || _phase is Phase.Idle or Phase.NoZone) return;

        switch (_phase)
        {
            case Phase.GlideIn:
            case Phase.FloatDown:
                Snap(_x, _y);
                _pet.Flap(false);
                _pet.Land();
                _phase = Phase.Ground;
                Wait(240);
                break;

            case Phase.Walk:
                _pet.Walk(false);
                Snap(_x, _y);
                _phase = Phase.Ground;
                ChooseNext();
                break;

            case Phase.Crouch:
                StartRise();
                break;

            case Phase.Rise:
                StartFloatDown();
                break;

            case Phase.Ground:
                ChooseNext();
                break;
        }
    }

    void ChooseNext()
    {
        if (_zones.Count == 0)
        {
            FadeOutNoZone();
            return;
        }

        _zoneIndex = Math.Clamp(_zoneIndex, 0, _zones.Count - 1);
        bool mustJump = _zones.Count >= 2 && _stepsInZone >= 3;
        int roll = _random.Next(100);

        if (mustJump || roll >= 82)
        {
            _jumpTargetZone = _zones.Count >= 2 ? 1 - _zoneIndex : 0;
            _jumpTargetX = RandomX(_zones[_jumpTargetZone]);
            _pet.Face(_jumpTargetX >= _x);
            _pet.Walk(false);
            _pet.Crouch(120);
            _phase = Phase.Crouch;
            Wait(120);
            return;
        }

        _stepsInZone++;
        if (roll < 55)
        {
            double targetX = PickWalkX(_zones[_zoneIndex]);
            double distance = Math.Abs(targetX - _x);
            int ms = Math.Max(180, (int)Math.Round(distance / WalkSpeed * 1000));
            _pet.Face(targetX >= _x);
            _pet.Walk(true);
            _pos.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(_x, targetX, TimeSpan.FromMilliseconds(ms)));
            _x = targetX;
            _phase = Phase.Walk;
            Wait(ms);
        }
        else if (roll < 70)
        {
            _pet.Blink();
            _phase = Phase.Ground;
            Wait(_random.Next(700, 1601));
        }
        else
        {
            _pet.Peck();
            _phase = Phase.Ground;
            Wait(640);
        }
    }

    void StartRise()
    {
        _pet.Uncrouch();
        _pet.Flap(true);
        double peakY = Math.Max(4, _y - JumpRise);
        double midX = _x + (_jumpTargetX - _x) * 0.2;
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        ease.Freeze();
        var duration = TimeSpan.FromMilliseconds(260);
        _pos.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(_y, peakY, duration) { EasingFunction = ease });
        _pos.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(_x, midX, duration) { EasingFunction = ease });
        _x = midX;
        _y = peakY;
        _phase = Phase.Rise;
        Wait(260);
    }

    void StartFloatDown()
    {
        if (_zones.Count == 0)
        {
            FadeOutNoZone();
            return;
        }
        _jumpTargetZone = Math.Clamp(_jumpTargetZone, 0, _zones.Count - 1);
        double targetX = Math.Clamp(_jumpTargetX, _zones[_jumpTargetZone].Left, _zones[_jumpTargetZone].Right);
        double targetY = FloorY;
        AnimateGlide(_x, _y, targetX, targetY, 1000);
        _zoneIndex = _jumpTargetZone;
        _stepsInZone = 0;
        _x = targetX;
        _y = targetY;
        _phase = Phase.FloatDown;
        Wait(1000);
    }

    void SleepOnFloor()
    {
        _timer.Stop();
        _pet.ClearMotion();
        _pet.Still = true;
        if (_zones.Count == 0)
        {
            FadeOutNoZone();
            return;
        }
        _zoneIndex = 0;
        _x = (_zones[0].Left + _zones[0].Right) / 2;
        _y = FloorY;
        Snap(_x, _y);
        _pet.Face(true);
        _phase = Phase.Ground;
    }

    void FadeOutNoZone()
    {
        _timer.Stop();
        _pet.ClearMotion();
        Snap(_pos.X, _pos.Y);
        _phase = Phase.NoZone;
        BeginAnimation(OpacityProperty, new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(150)));
    }

    void AnimateGlide(double fromX, double fromY, double toX, double toY, int ms)
    {
        var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
        ease.Freeze();
        var yAnim = new DoubleAnimation(fromY, toY, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease };
        var xAnim = MakeSwayX(fromX, toX, ms, ease);
        _pos.BeginAnimation(TranslateTransform.YProperty, yAnim);
        _pos.BeginAnimation(TranslateTransform.XProperty, xAnim);
    }

    void SlideTo(double fromX, double fromY, double toX, double toY, int ms)
    {
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        ease.Freeze();
        var duration = TimeSpan.FromMilliseconds(ms);
        _pos.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(fromX, toX, duration) { EasingFunction = ease });
        _pos.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(fromY, toY, duration) { EasingFunction = ease });
        _x = toX;
        _y = toY;
    }

    void Snap(double x, double y)
    {
        _pos.X = x;
        _pos.Y = y;
        _pos.BeginAnimation(TranslateTransform.XProperty, null);
        _pos.BeginAnimation(TranslateTransform.YProperty, null);
    }

    void Wait(int ms)
    {
        _timer.Stop();
        _timer.Interval = TimeSpan.FromMilliseconds(ms);
        _timer.Start();
    }

    double RandomX((double Left, double Right) zone) =>
        zone.Left + _random.NextDouble() * (zone.Right - zone.Left);

    double PickWalkX((double Left, double Right) zone)
    {
        double minStep = Math.Min(16, (zone.Right - zone.Left) * 0.4);
        double target = RandomX(zone);
        for (int i = 0; i < 4 && Math.Abs(target - _x) < minStep; i++)
            target = RandomX(zone);
        return target;
    }

    int NearestZone(double x)
    {
        int best = 0;
        double bestDist = double.MaxValue;
        for (int i = 0; i < _zones.Count; i++)
        {
            double dist = Math.Abs(x - Math.Clamp(x, _zones[i].Left, _zones[i].Right));
            if (dist < bestDist)
            {
                bestDist = dist;
                best = i;
            }
        }
        return best;
    }

    static DoubleAnimationUsingKeyFrames MakeSwayX(double from, double to, int ms, SineEase ease)
    {
        var anim = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(ms) };
        double dir = to >= from ? 1 : -1;
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(from, KeyTime.FromPercent(0)));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(Lerp(from, to, 0.25) + dir * Sway, KeyTime.FromPercent(0.25), ease));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(Lerp(from, to, 0.50) - dir * Sway, KeyTime.FromPercent(0.50), ease));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(Lerp(from, to, 0.75) + dir * (Sway * 0.65), KeyTime.FromPercent(0.75), ease));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(to, KeyTime.FromPercent(1), ease));
        return anim;
    }

    static double Lerp(double a, double b, double t) => a + (b - a) * t;
}
