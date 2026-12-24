using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using GlassIsland.Core;

namespace GlassIsland.App.Notch;

/// <summary>Açık sayfalı panelde süzülen, yürüyen, gagalayan ve kısa uçuşlar yapan civciv katmanı.</summary>
internal sealed class PetRoam : Canvas
{
    const double PetSize = 24, FloorPad = 3, WalkSpeed = 34;
    const double HopRise = 22, CrossRise = 40;
    const int HopMs = 750, CrossMs = 1150, GlideMs = 1200;

    static readonly SineEase WalkEase = CreateWalkEase();

    enum Phase { Idle, Ground, Walk, Crouch, Fly, NoZone }

    readonly PetView _pet = new() { Auto = false };
    readonly TranslateTransform _pos = new();
    readonly DispatcherTimer _timer = new();
    readonly Random _random = new();

    Phase _phase = Phase.Idle;
    bool _still, _facingRight = true, _justFlew;
    double _height;
    IReadOnlyList<(double Left, double Right)> _zones = Array.Empty<(double, double)>();
    int _zoneIndex;
    double _x, _y;
    (int Zone, double X, double Rise, int Ms) _flight;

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
        _justFlew = false;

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

        // Üst ortadan rastgele bölgenin iç kenarına yakın bir noktaya süzülür.
        double startX = (width - PetSize) / 2;
        const double startY = 4;
        int targetZone = _random.Next(_zones.Count);
        double targetX = GlideTarget(targetZone);

        Snap(startX, startY);
        StartFlight(startX, startY, targetX, FloorY, rise: 0, GlideMs, targetZone);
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
            if (Math.Abs(targetX - curX) > 1) Face(targetX >= curX);
            SlideTo(curX, curY, targetX, targetY, 250);
            _phase = Phase.Walk;
            Wait(250);
            return;
        }

        // Uçuş sırasında boyut değişirse mevcut konumdan yeni zemine yükselişsiz yönel.
        double airX = _pos.X, airY = _pos.Y;
        int zone = NearestZone(_x);
        double landX = Math.Clamp(_x, _zones[zone].Left, _zones[zone].Right);
        double landY = FloorY;
        double span = Math.Max(1, landY - 4);
        int ms = Math.Clamp((int)Math.Round(Math.Abs(landY - airY) / span * 1000), 250, 1000);
        StartFlight(airX, airY, landX, landY, rise: 0, ms, zone);
    }

    public void Stop()
    {
        _timer.Stop();
        _justFlew = false;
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
            case Phase.Fly:
                Snap(_x, _y);
                _pet.Flap(false);
                _pet.Land();
                _justFlew = true;
                _phase = Phase.Ground;
                Wait(_random.Next(1500, 5001));
                break;

            case Phase.Walk:
                _pet.Walk(false);
                Snap(_x, _y);
                _phase = Phase.Ground;
                Wait(_random.Next(600, 3501));
                break;

            case Phase.Crouch:
                if (_zones.Count == 0)
                {
                    FadeOutNoZone();
                    return;
                }
                _pet.Uncrouch();
                int zone = Math.Clamp(_flight.Zone, 0, _zones.Count - 1);
                double targetX = Math.Clamp(_flight.X, _zones[zone].Left, _zones[zone].Right);
                StartFlight(_x, _y, targetX, FloorY, _flight.Rise, _flight.Ms, zone);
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
        int roll = _random.Next(_justFlew ? 90 : 100);
        _justFlew = false;

        if (roll < 50)
        {
            Stand();
        }
        else if (roll < 77)
        {
            double? targetX = PickWalkTarget(_zones[_zoneIndex]);
            if (targetX is double dest) StartWalk(dest);
            else Stand();
        }
        else if (roll < 90)
        {
            _pet.Peck();
            _phase = Phase.Ground;
            Wait(560 + _random.Next(800, 2501));
        }
        else if (roll < 97)
        {
            double targetX = PetPath.HopTarget(_x, _zones, _zoneIndex, _random.NextDouble(), _random.NextDouble());
            QueueFlight(_zoneIndex, targetX, HopRise, HopMs);
        }
        else if (_zones.Count >= 2)
        {
            double innerEdge = _zoneIndex == 0 ? _zones[0].Right : _zones[1].Left;
            if (Math.Abs(innerEdge - _x) <= 60)
            {
                double targetX = PetPath.CrossTarget(_zones, _zoneIndex, _random.NextDouble());
                QueueFlight(1 - _zoneIndex, targetX, CrossRise, CrossMs);
            }
            else
            {
                double step = 18 + _random.NextDouble() * 52;
                double targetX = innerEdge > _x
                    ? Math.Min(innerEdge, _x + step)
                    : Math.Max(innerEdge, _x - step);
                StartWalk(targetX);
            }
        }
        else
        {
            Stand();
        }
    }

    void Stand()
    {
        if (_random.Next(3) == 0) Face(!_facingRight);
        if (_random.Next(3) == 0) _pet.Blink();
        _phase = Phase.Ground;
        Wait(_random.Next(1500, 6001));
    }

    void StartWalk(double targetX)
    {
        double distance = Math.Abs(targetX - _x);
        if (distance < 10)
        {
            Stand();
            return;
        }
        int ms = Math.Max(180, (int)Math.Round(distance / WalkSpeed * 1000));
        Face(targetX >= _x);
        _pet.Walk(true);
        _pos.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(_x, targetX, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = WalkEase,
        });
        _x = targetX;
        _phase = Phase.Walk;
        Wait(ms);
    }

    void QueueFlight(int targetZone, double targetX, double rise, int ms)
    {
        _flight = (targetZone, targetX, rise, ms);
        if (Math.Abs(targetX - _x) > 0.5) Face(targetX >= _x);
        _pet.Walk(false);
        _pet.Crouch(120);
        _phase = Phase.Crouch;
        Wait(120);
    }

    void StartFlight(double fromX, double fromY, double toX, double toY, double rise, int ms, int targetZone)
    {
        _zoneIndex = targetZone;
        _x = toX;
        _y = toY;
        if (Math.Abs(toX - fromX) > 0.5) Face(toX >= fromX);
        _pet.Flap(true);
        AnimateFlight(fromX, fromY, toX, toY, rise, ms);
        _phase = Phase.Fly;
        Wait(ms);
    }

    void SleepOnFloor()
    {
        _timer.Stop();
        _justFlew = false;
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
        Face(true);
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

    void AnimateFlight(double fromX, double fromY, double toX, double toY, double rise, int ms)
    {
        double clampedRise = rise > 0 ? Math.Max(0, Math.Min(rise, Math.Min(fromY, toY) - 4)) : 0;
        var points = PetPath.Flight(fromX, fromY, toX, toY, clampedRise);
        var duration = TimeSpan.FromMilliseconds(ms);
        var xAnim = new DoubleAnimationUsingKeyFrames { Duration = duration };
        var yAnim = new DoubleAnimationUsingKeyFrames { Duration = duration };
        int last = points.Count - 1;
        for (int i = 0; i <= last; i++)
        {
            var keyTime = KeyTime.FromPercent((double)i / last);
            xAnim.KeyFrames.Add(new LinearDoubleKeyFrame(points[i].X, keyTime));
            yAnim.KeyFrames.Add(new LinearDoubleKeyFrame(points[i].Y, keyTime));
        }
        _pos.BeginAnimation(TranslateTransform.XProperty, xAnim);
        _pos.BeginAnimation(TranslateTransform.YProperty, yAnim);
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

    void Face(bool right)
    {
        _facingRight = right;
        _pet.Face(right);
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

    double GlideTarget(int zone)
    {
        var (left, right) = _zones[zone];
        if (_zones.Count == 1) return (left + right) / 2;
        double offset = _random.NextDouble() * 40;
        return zone == 0
            ? Math.Clamp(right - offset, left, right)
            : Math.Clamp(left + offset, left, right);
    }

    double? PickWalkTarget((double Left, double Right) zone)
    {
        if (Math.Max(_x - zone.Left, zone.Right - _x) < 10) return null;
        double step = 18 + _random.NextDouble() * 52;
        double dir = _random.Next(2) == 0 ? -1 : 1;
        double target = _x + dir * step;
        if (target < zone.Left || target > zone.Right)
        {
            double flipped = Math.Clamp(_x - dir * step, zone.Left, zone.Right);
            target = Math.Abs(flipped - _x) >= 10 ? flipped : Math.Clamp(target, zone.Left, zone.Right);
        }
        return Math.Abs(target - _x) >= 10 ? target : null;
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

    static SineEase CreateWalkEase()
    {
        var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
        ease.Freeze();
        return ease;
    }
}
