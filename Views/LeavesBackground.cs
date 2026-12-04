using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Nimbus.Services;
using Path = System.Windows.Shapes.Path;

namespace Nimbus.Views;

/// <summary>
/// The theme's particles (leaves, petals, snow, fireflies, embers, hearts, rain or stars) drifting
/// behind the UI. Animations run on WPF's render
/// thread, so the cost is tiny; it can be switched off in Settings.
/// </summary>
public sealed class LeavesBackground : Canvas
{
    private const int LeafCount = 16;
    private const int SnowCount = 42;
    private const int PetalCount = 22;
    private const int FireflyCount = 26;
    private const int EmberCount = 34;
    private const int HeartCount = 20;
    private const int RainCount = 70;
    private const int StarCount = 80;

    // A heart and a four-pointed sparkle, both in a 20x20 box.
    private static readonly Geometry Heart = Geometry.Parse(
        "M10,18 C10,18 1,12 1,6.5 C1,3.5 3.5,1 6.5,1 C8.2,1 9.4,2 10,3.2 C10.6,2 11.8,1 13.5,1 C16.5,1 19,3.5 19,6.5 C19,12 10,18 10,18 Z");
    private static readonly Geometry Sparkle = Geometry.Parse(
        "M10,0 L11.8,8.2 L20,10 L11.8,11.8 L10,20 L8.2,11.8 L0,10 L8.2,8.2 Z");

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

        var theme = Nimbus.Services.ThemeManager.Info;
        _colors = theme.ParticleColors.Length > 0
            ? Array.ConvertAll(theme.ParticleColors, Nimbus.Services.ThemeManager.C)
            : PetalColors;

        switch (theme.Particles)
        {
            case ParticleStyle.Snow: for (int i = 0; i < SnowCount; i++) AddSnow(); break;
            case ParticleStyle.Petals: for (int i = 0; i < PetalCount; i++) AddPetal(); break;
            case ParticleStyle.Fireflies: for (int i = 0; i < FireflyCount; i++) AddFirefly(); break;
            case ParticleStyle.Embers: for (int i = 0; i < EmberCount; i++) AddEmber(); break;
            case ParticleStyle.Hearts: for (int i = 0; i < HeartCount; i++) AddHeart(); break;
            case ParticleStyle.Rain: for (int i = 0; i < RainCount; i++) AddRain(); break;
            case ParticleStyle.Stars: for (int i = 0; i < StarCount; i++) AddStar(); break;
            default: for (int i = 0; i < LeafCount; i++) AddLeaf(); break;
        }
    }

    /// <summary>The current theme's particle colours.</summary>
    private Color[] _colors = PetalColors;

    private Color PickColor() => _colors[_rng.Next(_colors.Length)];

    /// <summary>A soft round glow: bright centre fading to transparent (cheaper than a blur effect).</summary>
    private static RadialGradientBrush GlowBrush(Color c)
    {
        var brush = new RadialGradientBrush();
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0xFF,
            (byte)((c.R + 255 * 2) / 3), (byte)((c.G + 255 * 2) / 3), (byte)((c.B + 255 * 2) / 3)), 0.0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0xCC, c.R, c.G, c.B), 0.25));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, c.R, c.G, c.B), 1.0));
        brush.Freeze();
        return brush;
    }

    private void AddEmber()
    {
        double size = 4 + _rng.NextDouble() * 9;
        var ember = new Ellipse { Width = size, Height = size, Fill = GlowBrush(PickColor()), Opacity = 0 };
        var sway = new TranslateTransform();
        var rise = new TranslateTransform();
        ember.RenderTransform = new TransformGroup { Children = { sway, rise } };

        SetLeft(ember, _rng.NextDouble() * ActualWidth);
        SetTop(ember, 0);
        Children.Add(ember);

        // Embers float UP from below the window to above it.
        var riseTime = TimeSpan.FromSeconds(9 + _rng.NextDouble() * 12);
        Start(rise, TranslateTransform.YProperty,
            new DoubleAnimation(ActualHeight + 20, -30, riseTime) { RepeatBehavior = RepeatBehavior.Forever }, riseTime);

        double drift = 10 + _rng.NextDouble() * 35;
        var swayAnim = new DoubleAnimation(-drift, drift, TimeSpan.FromSeconds(2 + _rng.NextDouble() * 3))
        {
            AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };
        Start(sway, TranslateTransform.XProperty, swayAnim, swayAnim.Duration.TimeSpan);

        // Flicker.
        var flicker = new DoubleAnimation(0.15, 0.5 + _rng.NextDouble() * 0.4, TimeSpan.FromSeconds(0.4 + _rng.NextDouble() * 0.9))
        {
            AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
        };
        StartOpacity(ember, flicker);
    }

    private void AddHeart()
    {
        double size = 10 + _rng.NextDouble() * 14;
        var heart = new Path
        {
            Data = Heart,
            Fill = new SolidColorBrush(PickColor()),
            Stretch = Stretch.Uniform,
            Width = size,
            Height = size,
            Opacity = 0.16 + _rng.NextDouble() * 0.22,
            RenderTransformOrigin = new Point(0.5, 0.5),
        };
        var rotate = new RotateTransform(-20 + _rng.Next(40));
        var sway = new TranslateTransform();
        var fall = new TranslateTransform();
        heart.RenderTransform = new TransformGroup { Children = { rotate, sway, fall } };

        SetLeft(heart, _rng.NextDouble() * ActualWidth);
        SetTop(heart, 0);
        Children.Add(heart);

        var fallTime = TimeSpan.FromSeconds(22 + _rng.NextDouble() * 18);
        Start(fall, TranslateTransform.YProperty,
            new DoubleAnimation(-30, ActualHeight + 30, fallTime) { RepeatBehavior = RepeatBehavior.Forever }, fallTime);

        double drift = 20 + _rng.NextDouble() * 40;
        var swayAnim = new DoubleAnimation(-drift, drift, TimeSpan.FromSeconds(3.5 + _rng.NextDouble() * 3))
        {
            AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };
        Start(sway, TranslateTransform.XProperty, swayAnim, swayAnim.Duration.TimeSpan);

        // A gentle rock instead of a spin, so hearts stay the right way up.
        var rock = new DoubleAnimation(rotate.Angle - 15, rotate.Angle + 15, TimeSpan.FromSeconds(2 + _rng.NextDouble() * 2))
        {
            AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };
        Start(rotate, RotateTransform.AngleProperty, rock, rock.Duration.TimeSpan);
    }

    private void AddRain()
    {
        double length = 14 + _rng.NextDouble() * 26;
        var drop = new Rectangle
        {
            Width = 1.3,
            Height = length,
            RadiusX = 0.6,
            RadiusY = 0.6,
            Fill = new SolidColorBrush(PickColor()),
            Opacity = 0.12 + _rng.NextDouble() * 0.25,
        };
        var fall = new TranslateTransform();
        // Falling first and then tilting the whole thing makes the drop move along its own slant.
        drop.RenderTransform = new TransformGroup { Children = { fall, new RotateTransform(12) } };

        SetLeft(drop, _rng.NextDouble() * (ActualWidth + 120));
        SetTop(drop, 0);
        Children.Add(drop);

        // Fast and slightly slanted, like rain past a window.
        var fallTime = TimeSpan.FromSeconds(1.1 + _rng.NextDouble() * 1.4);
        Start(fall, TranslateTransform.YProperty,
            new DoubleAnimation(-length - 20, ActualHeight + 30, fallTime) { RepeatBehavior = RepeatBehavior.Forever }, fallTime);
    }

    private void AddStar()
    {
        bool sparkle = _rng.Next(7) == 0;
        double size = sparkle ? 8 + _rng.NextDouble() * 8 : 1.5 + _rng.NextDouble() * 2.5;
        var color = PickColor();
        Shape star = sparkle
            ? new Path { Data = Sparkle, Fill = new SolidColorBrush(color), Stretch = Stretch.Uniform }
            : new Ellipse { Fill = new SolidColorBrush(color) };
        star.Width = size;
        star.Height = size;
        star.Opacity = 0;

        SetLeft(star, _rng.NextDouble() * ActualWidth);
        SetTop(star, _rng.NextDouble() * ActualHeight);
        Children.Add(star);

        var twinkle = new DoubleAnimation(0.05, (sparkle ? 0.35 : 0.3) + _rng.NextDouble() * 0.45,
            TimeSpan.FromSeconds(1.5 + _rng.NextDouble() * 3.5))
        {
            AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };
        StartOpacity(star, twinkle);
    }

    private void StartOpacity(UIElement element, AnimationTimeline animation)
    {
        var clock = animation.CreateClock();
        element.ApplyAnimationClock(OpacityProperty, clock);
        _clocks.Add(clock);
        clock.Controller?.Seek(TimeSpan.FromSeconds(_rng.NextDouble() * animation.Duration.TimeSpan.TotalSeconds), TimeSeekOrigin.BeginTime);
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
            Fill = new SolidColorBrush(PickColor()),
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

        var fly = new Ellipse { Width = size, Height = size, Fill = GlowBrush(PickColor()), Opacity = 0 };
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

        var white = new SolidColorBrush(PickColor());
        Shape flake = bigFlake
            ? new Path { Data = Flake, Stroke = white, StrokeThickness = 1.4, Stretch = Stretch.Uniform }
            : new Ellipse { Fill = white };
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
