using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace Nimbus.Views;

/// <summary>
/// Slow, faint autumn leaves drifting down behind the UI. Animations run on WPF's render
/// thread, so the cost is tiny; it can be switched off in Settings.
/// </summary>
public sealed class LeavesBackground : Canvas
{
    private const int LeafCount = 16;
    private const int SnowCount = 42;
    private const int PetalCount = 22;
    private const int FireflyCount = 26;

    // A cherry-blossom petal with the little notch at the tip.
    private static readonly Geometry Petal = Geometry.Parse(
        "M10,20 C3,15 2,6 7,1 L10,4 L13,1 C18,6 17,15 10,20 Z");

    private static readonly Color[] PetalColors =
    {
        Color.FromRgb(0xFF, 0xC6, 0xDE),
        Color.FromRgb(0xFF, 0xB0, 0xD0),
        Color.FromRgb(0xF7, 0x9F, 0xC4),
        Color.FromRgb(0xFF, 0xE0, 0xEC),
    };

    // Six-armed snowflake for Winter.
    private static readonly Geometry Flake = Geometry.Parse(
        "M10,0 L10,20 M1.3,5 L18.7,15 M1.3,15 L18.7,5 M10,3 L8,1 M10,3 L12,1 M10,17 L8,19 M10,17 L12,19");

    // A simple maple leaf in a 20x20 box, plus a plain oval leaf for variety.
    private static readonly Geometry Maple = Geometry.Parse(
        "M10,0 L12,5 L17,3 L15,8 L20,9 L15,12 L17,16 L11,14 L10.6,20 L9.4,20 L9,14 L3,16 L5,12 L0,9 L5,8 L3,3 L8,5 Z");
    private static readonly Geometry Oval = Geometry.Parse(
        "M10,0 C16,4 17,12 10,18 L10,20 L9.6,20 L9.6,18 C3,12 4,4 10,0 Z");

    private static readonly Color[] LeafColors =
    {
        Color.FromRgb(0xE0, 0x7A, 0x3F), // pumpkin
        Color.FromRgb(0xD9, 0x62, 0x2B), // burnt orange
        Color.FromRgb(0xF2, 0xB4, 0x5C), // amber
        Color.FromRgb(0xB5, 0x43, 0x2A), // rust
        Color.FromRgb(0x9C, 0x3B, 0x25), // maple red
    };

    private readonly Random _rng = new();
    private readonly List<AnimationClock> _clocks = new();

    public LeavesBackground()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        SizeChanged += (_, e) => { if (Math.Abs(e.PreviousSize.Height - e.NewSize.Height) > 40) Rebuild(); };
        IsVisibleChanged += (_, _) => { if (IsVisible) Rebuild(); else Clear(); };
        Nimbus.Services.ThemeManager.Changed += () => Dispatcher.InvokeAsync(Rebuild);
    }

    private void Clear()
    {
        foreach (var c in _clocks) c.Controller?.Stop();
        _clocks.Clear();
        Children.Clear();
    }

    private void Rebuild()
    {
        Clear();
        if (!IsVisible || ActualWidth < 50 || ActualHeight < 50) return;

        switch (Nimbus.Services.ThemeManager.Current)
        {
            case "Winter": for (int i = 0; i < SnowCount; i++) AddSnow(); break;
            case "Spring": for (int i = 0; i < PetalCount; i++) AddPetal(); break;
            case "Summer": for (int i = 0; i < FireflyCount; i++) AddFirefly(); break;
            default: for (int i = 0; i < LeafCount; i++) AddLeaf(); break;
        }
    }

    private void AddLeaf()
    {
        double size = 14 + _rng.NextDouble() * 18;
        var color = LeafColors[_rng.Next(LeafColors.Length)];

        var leaf = new Path
        {
            Data = _rng.Next(3) == 0 ? Oval : Maple,
            Fill = new SolidColorBrush(color),
            Stretch = Stretch.Uniform,
            Width = size,
            Height = size,
            Opacity = 0.10 + _rng.NextDouble() * 0.14,
            RenderTransformOrigin = new Point(0.5, 0.5),
        };

        var rotate = new RotateTransform(_rng.Next(360));
        var sway = new TranslateTransform();
        var fall = new TranslateTransform();
        leaf.RenderTransform = new TransformGroup { Children = { rotate, sway, fall } };

        SetLeft(leaf, _rng.NextDouble() * ActualWidth);
        SetTop(leaf, 0);
        Children.Add(leaf);

        // Fall from just above the top to just below the bottom, forever.
        var fallTime = TimeSpan.FromSeconds(16 + _rng.NextDouble() * 18);
        var fallAnim = new DoubleAnimation(-60, ActualHeight + 60, fallTime) { RepeatBehavior = RepeatBehavior.Forever };
        Start(fall, TranslateTransform.YProperty, fallAnim, randomStart: fallTime);

        // Gentle side-to-side drift.
        double swayAmount = 20 + _rng.NextDouble() * 40;
        var swayAnim = new DoubleAnimation(-swayAmount, swayAmount, TimeSpan.FromSeconds(2.5 + _rng.NextDouble() * 3))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };
        Start(sway, TranslateTransform.XProperty, swayAnim, randomStart: swayAnim.Duration.TimeSpan);

        // Slow tumble.
        double spin = (_rng.Next(2) == 0 ? -1 : 1) * 360;
        var spinAnim = new DoubleAnimation(rotate.Angle, rotate.Angle + spin, TimeSpan.FromSeconds(10 + _rng.NextDouble() * 14))
        {
            RepeatBehavior = RepeatBehavior.Forever,
        };
        Start(rotate, RotateTransform.AngleProperty, spinAnim, randomStart: TimeSpan.Zero);
    }

    private void AddPetal()
    {
        double size = 9 + _rng.NextDouble() * 10;
        var petal = new Path
        {
            Data = Petal,
            Fill = new SolidColorBrush(PetalColors[_rng.Next(PetalColors.Length)]),
            Stretch = Stretch.Uniform,
            Width = size,
            Height = size,
            Opacity = 0.18 + _rng.NextDouble() * 0.22,
            RenderTransformOrigin = new Point(0.5, 0.5),
        };

        var rotate = new RotateTransform(_rng.Next(360));
        var sway = new TranslateTransform();
        var fall = new TranslateTransform();
        petal.RenderTransform = new TransformGroup { Children = { rotate, sway, fall } };

        SetLeft(petal, _rng.NextDouble() * ActualWidth);
        SetTop(petal, 0);
        Children.Add(petal);

        // Petals float: slower than leaves, wide lazy swings, quick flutter.
        var fallTime = TimeSpan.FromSeconds(20 + _rng.NextDouble() * 18);
        Start(fall, TranslateTransform.YProperty,
            new DoubleAnimation(-30, ActualHeight + 30, fallTime) { RepeatBehavior = RepeatBehavior.Forever }, fallTime);

        double drift = 30 + _rng.NextDouble() * 50;
        var swayAnim = new DoubleAnimation(-drift, drift, TimeSpan.FromSeconds(3.5 + _rng.NextDouble() * 3))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };
        Start(sway, TranslateTransform.XProperty, swayAnim, swayAnim.Duration.TimeSpan);

        var flutter = new DoubleAnimation(rotate.Angle - 50, rotate.Angle + 50, TimeSpan.FromSeconds(1.8 + _rng.NextDouble() * 2))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };
        Start(rotate, RotateTransform.AngleProperty, flutter, flutter.Duration.TimeSpan);
    }

    private void AddFirefly()
    {
        double size = 8 + _rng.NextDouble() * 10;

        // A soft glow: bright centre fading to transparent (no expensive blur effect needed).
        var glow = new RadialGradientBrush();
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(0xFF, 0xFF, 0xF4, 0xB0), 0.0));
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(0xCC, 0xFF, 0xD4, 0x47), 0.25));
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xB2, 0x1F), 1.0));

        var fly = new Ellipse { Width = size, Height = size, Fill = glow, Opacity = 0 };
        var move = new TranslateTransform();
        fly.RenderTransform = move;

        SetLeft(fly, _rng.NextDouble() * ActualWidth);
        SetTop(fly, _rng.NextDouble() * ActualHeight);
        Children.Add(fly);

        // Wander around a home spot...
        var wanderX = new DoubleAnimation(-(20 + _rng.NextDouble() * 50), 20 + _rng.NextDouble() * 50,
            TimeSpan.FromSeconds(5 + _rng.NextDouble() * 6))
        {
            AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };
        Start(move, TranslateTransform.XProperty, wanderX, wanderX.Duration.TimeSpan);

        var wanderY = new DoubleAnimation(-(15 + _rng.NextDouble() * 40), 15 + _rng.NextDouble() * 40,
            TimeSpan.FromSeconds(4 + _rng.NextDouble() * 6))
        {
            AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };
        Start(move, TranslateTransform.YProperty, wanderY, wanderY.Duration.TimeSpan);

        // ...and blink on and off.
        var blink = new DoubleAnimation(0.05, 0.55 + _rng.NextDouble() * 0.35, TimeSpan.FromSeconds(1.2 + _rng.NextDouble() * 2.2))
        {
            AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };
        var clock = blink.CreateClock();
        fly.ApplyAnimationClock(OpacityProperty, clock);
        _clocks.Add(clock);
        clock.Controller?.Seek(TimeSpan.FromSeconds(_rng.NextDouble() * blink.Duration.TimeSpan.TotalSeconds), TimeSeekOrigin.BeginTime);
    }

    private void AddSnow()
    {
        bool bigFlake = _rng.Next(5) == 0;
        double size = bigFlake ? 10 + _rng.NextDouble() * 8 : 3 + _rng.NextDouble() * 5;

        Shape flake = bigFlake
            ? new Path { Data = Flake, Stroke = Brushes.White, StrokeThickness = 1.4, Stretch = Stretch.Uniform }
            : new Ellipse { Fill = Brushes.White };
        flake.Width = size;
        flake.Height = size;
        flake.Opacity = 0.18 + _rng.NextDouble() * 0.32;
        flake.RenderTransformOrigin = new Point(0.5, 0.5);

        var rotate = new RotateTransform(_rng.Next(360));
        var sway = new TranslateTransform();
        var fall = new TranslateTransform();
        flake.RenderTransform = new TransformGroup { Children = { rotate, sway, fall } };

        SetLeft(flake, _rng.NextDouble() * ActualWidth);
        SetTop(flake, 0);
        Children.Add(flake);

        // Small flakes fall slower (they look further away).
        var fallTime = TimeSpan.FromSeconds((bigFlake ? 14 : 20) + _rng.NextDouble() * 16);
        Start(fall, TranslateTransform.YProperty,
            new DoubleAnimation(-20, ActualHeight + 20, fallTime) { RepeatBehavior = RepeatBehavior.Forever }, fallTime);

        double drift = 8 + _rng.NextDouble() * 22;
        var swayAnim = new DoubleAnimation(-drift, drift, TimeSpan.FromSeconds(3 + _rng.NextDouble() * 4))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };
        Start(sway, TranslateTransform.XProperty, swayAnim, swayAnim.Duration.TimeSpan);

        if (bigFlake)
            Start(rotate, RotateTransform.AngleProperty,
                new DoubleAnimation(rotate.Angle, rotate.Angle + 360, TimeSpan.FromSeconds(18 + _rng.NextDouble() * 20))
                { RepeatBehavior = RepeatBehavior.Forever }, TimeSpan.Zero);
    }

    private void Start(Animatable target, DependencyProperty property, AnimationTimeline animation, TimeSpan randomStart)
    {
        var clock = animation.CreateClock();
        target.ApplyAnimationClock(property, clock);
        _clocks.Add(clock);

        // Jump each leaf to a random point in its cycle so they don't all start at the top together.
        if (randomStart > TimeSpan.Zero)
            clock.Controller?.Seek(TimeSpan.FromSeconds(_rng.NextDouble() * randomStart.TotalSeconds), TimeSeekOrigin.BeginTime);
    }
}
