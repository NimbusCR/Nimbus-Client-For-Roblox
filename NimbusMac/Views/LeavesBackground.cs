using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Nimbus.Services;

namespace Nimbus.Views;

/// <summary>
/// Faint seasonal particles drifting behind the UI: autumn leaves, winter snow, spring petals
/// or summer fireflies. Drawn directly at ~30 frames a second, so the cost is tiny; it can be
/// switched off in Settings.
/// </summary>
public sealed class LeavesBackground : Control
{
    private const int LeafCount = 16, SnowCount = 42, PetalCount = 22, FireflyCount = 26;

    // Shapes in a 20x20 box.
    private static readonly Geometry Petal = StreamGeometry.Parse("M10,20 C3,15 2,6 7,1 L10,4 L13,1 C18,6 17,15 10,20 Z");
    private static readonly Geometry Flake = StreamGeometry.Parse(
        "M10,0 L10,20 M1.3,5 L18.7,15 M1.3,15 L18.7,5 M10,3 L8,1 M10,3 L12,1 M10,17 L8,19 M10,17 L12,19");
    private static readonly Geometry Maple = StreamGeometry.Parse(
        "M10,0 L12,5 L17,3 L15,8 L20,9 L15,12 L17,16 L11,14 L10.6,20 L9.4,20 L9,14 L3,16 L5,12 L0,9 L5,8 L3,3 L8,5 Z");
    private static readonly Geometry Oval = StreamGeometry.Parse("M10,0 C16,4 17,12 10,18 L10,20 L9.6,20 L9.6,18 C3,12 4,4 10,0 Z");

    private static readonly Color[] LeafColors =
    {
        Color.FromRgb(0xE0, 0x7A, 0x3F), Color.FromRgb(0xD9, 0x62, 0x2B), Color.FromRgb(0xF2, 0xB4, 0x5C),
        Color.FromRgb(0xB5, 0x43, 0x2A), Color.FromRgb(0x9C, 0x3B, 0x25),
    };
    private static readonly Color[] PetalColors =
    {
        Color.FromRgb(0xFF, 0xC6, 0xDE), Color.FromRgb(0xFF, 0xB0, 0xD0), Color.FromRgb(0xF7, 0x9F, 0xC4), Color.FromRgb(0xFF, 0xE0, 0xEC),
    };

    private static readonly IBrush FireflyGlow = new RadialGradientBrush
    {
        GradientStops =
        {
            new GradientStop(Color.FromArgb(0xFF, 0xFF, 0xF4, 0xB0), 0.0),
            new GradientStop(Color.FromArgb(0xCC, 0xFF, 0xD4, 0x47), 0.25),
            new GradientStop(Color.FromArgb(0x00, 0xFF, 0xB2, 0x1F), 1.0),
        },
    };

    private enum Kind { Leaf, Petal, Snow, BigSnow, Firefly }

    private sealed class Particle
    {
        public Kind Kind;
        public Geometry? Shape;
        public IBrush? Fill;
        public IPen? Stroke;
        public double X, Y, Size, Opacity;
        public double FallSpeed;          // px per second
        public double SwayAmount, SwayPeriod, SwayPhase;
        public double Angle, Spin;        // degrees, degrees per second
        public double FlutterAmount, FlutterPeriod;
        public double WanderX, WanderY, WanderPeriodX, WanderPeriodY, BlinkPeriod, BlinkMax;
    }

    private readonly Random _rng = new();
    private readonly List<Particle> _particles = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private DateTime _last = DateTime.Now;
    private double _time;
    private string _builtFor = "";

    public LeavesBackground()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        _timer.Tick += (_, _) => Step();
        ThemeManager.Changed += () => Dispatcher.UIThread.Post(Rebuild);
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty) { if (IsVisible) Rebuild(); else Stop(); }
            else if (e.Property == BoundsProperty && e.OldValue is Rect old && Math.Abs(old.Height - Bounds.Height) > 40) Rebuild();
        };
        AttachedToVisualTree += (_, _) => Rebuild();
        DetachedFromVisualTree += (_, _) => Stop();
    }

    private void Stop()
    {
        _timer.Stop();
        _particles.Clear();
        InvalidateVisual();
    }

    private void Rebuild()
    {
        _particles.Clear();
        double w = Bounds.Width, h = Bounds.Height;
        if (!IsEffectivelyVisible || w < 50 || h < 50) { _timer.Stop(); return; }

        _builtFor = ThemeManager.Current;
        switch (_builtFor)
        {
            case "Winter": for (int i = 0; i < SnowCount; i++) _particles.Add(NewSnow(w, h)); break;
            case "Spring": for (int i = 0; i < PetalCount; i++) _particles.Add(NewPetal(w, h)); break;
            case "Summer": for (int i = 0; i < FireflyCount; i++) _particles.Add(NewFirefly(w, h)); break;
            default: for (int i = 0; i < LeafCount; i++) _particles.Add(NewLeaf(w, h)); break;
        }
        _last = DateTime.Now;
        _timer.Start();
    }

    private double R(double min, double max) => min + _rng.NextDouble() * (max - min);

    private Particle NewLeaf(double w, double h)
    {
        double fallTime = R(16, 34);
        return new Particle
        {
            Kind = Kind.Leaf, Shape = _rng.Next(3) == 0 ? Oval : Maple,
            Fill = new SolidColorBrush(LeafColors[_rng.Next(LeafColors.Length)]),
            Size = R(14, 32), Opacity = R(0.10, 0.24), X = R(0, w), Y = R(-60, h + 60),
            FallSpeed = (h + 120) / fallTime, SwayAmount = R(20, 60), SwayPeriod = R(5, 11), SwayPhase = R(0, Math.Tau),
            Angle = _rng.Next(360), Spin = (_rng.Next(2) == 0 ? -1 : 1) * 360 / R(10, 24),
        };
    }

    private Particle NewPetal(double w, double h)
    {
        double fallTime = R(20, 38);
        return new Particle
        {
            Kind = Kind.Petal, Shape = Petal, Fill = new SolidColorBrush(PetalColors[_rng.Next(PetalColors.Length)]),
            Size = R(9, 19), Opacity = R(0.18, 0.40), X = R(0, w), Y = R(-30, h + 30),
            FallSpeed = (h + 60) / fallTime, SwayAmount = R(30, 80), SwayPeriod = R(7, 13), SwayPhase = R(0, Math.Tau),
            Angle = _rng.Next(360), FlutterAmount = 50, FlutterPeriod = R(3.6, 7.6),
        };
    }

    private Particle NewSnow(double w, double h)
    {
        bool big = _rng.Next(5) == 0;
        double fallTime = (big ? 14 : 20) + R(0, 16);
        return new Particle
        {
            Kind = big ? Kind.BigSnow : Kind.Snow, Shape = big ? Flake : null,
            Fill = Brushes.White, Stroke = big ? new Pen(Brushes.White, 1.4) : null,
            Size = big ? R(10, 18) : R(3, 8), Opacity = R(0.18, 0.50), X = R(0, w), Y = R(-20, h + 20),
            FallSpeed = (h + 40) / fallTime, SwayAmount = R(8, 30), SwayPeriod = R(6, 14), SwayPhase = R(0, Math.Tau),
            Angle = _rng.Next(360), Spin = big ? 360 / R(18, 38) : 0,
        };
    }

    private Particle NewFirefly(double w, double h) => new()
    {
        Kind = Kind.Firefly, Fill = FireflyGlow, Size = R(8, 18), X = R(0, w), Y = R(0, h),
        WanderX = R(20, 70), WanderY = R(15, 55), WanderPeriodX = R(10, 22), WanderPeriodY = R(8, 20),
        SwayPhase = R(0, Math.Tau), BlinkPeriod = R(2.4, 6.8), BlinkMax = R(0.55, 0.90),
    };

    private void Step()
    {
        if (!IsEffectivelyVisible) { _timer.Stop(); return; }
        if (_builtFor != ThemeManager.Current) { Rebuild(); return; }

        var now = DateTime.Now;
        double dt = Math.Min(0.1, (now - _last).TotalSeconds);
        _last = now;
        _time += dt;

        double h = Bounds.Height, w = Bounds.Width;
        foreach (var p in _particles)
        {
            if (p.Kind == Kind.Firefly) continue;
            p.Y += p.FallSpeed * dt;
            p.Angle += p.Spin * dt;
            double margin = p.Size + 40;
            if (p.Y > h + margin) { p.Y = -margin; p.X = R(0, w); }
        }
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        foreach (var p in _particles)
        {
            if (p.Kind == Kind.Firefly)
            {
                double fx = p.X + Math.Sin(_time * Math.Tau / p.WanderPeriodX + p.SwayPhase) * p.WanderX;
                double fy = p.Y + Math.Sin(_time * Math.Tau / p.WanderPeriodY + p.SwayPhase * 1.7) * p.WanderY;
                double blink = 0.05 + (p.BlinkMax - 0.05) * (0.5 + 0.5 * Math.Sin(_time * Math.Tau / p.BlinkPeriod + p.SwayPhase));
                using (context.PushOpacity(blink))
                    context.DrawEllipse(p.Fill, null, new Point(fx, fy), p.Size / 2, p.Size / 2);
                continue;
            }

            double x = p.X + Math.Sin(_time * Math.Tau / p.SwayPeriod + p.SwayPhase) * p.SwayAmount;
            double angle = p.Angle + (p.FlutterAmount > 0 ? Math.Sin(_time * Math.Tau / p.FlutterPeriod + p.SwayPhase) * p.FlutterAmount : 0);

            using (context.PushOpacity(p.Opacity))
            {
                if (p.Shape is null)
                {
                    context.DrawEllipse(p.Fill, null, new Point(x, p.Y), p.Size / 2, p.Size / 2);
                    continue;
                }

                double scale = p.Size / 20.0;
                var transform = Matrix.CreateTranslation(-10, -10)
                              * Matrix.CreateRotation(angle * Math.PI / 180)
                              * Matrix.CreateScale(scale, scale)
                              * Matrix.CreateTranslation(x, p.Y);
                using (context.PushTransform(transform))
                    context.DrawGeometry(p.Stroke is null ? p.Fill : null, p.Stroke, p.Shape);
            }
        }
    }
}
