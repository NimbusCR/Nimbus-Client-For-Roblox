using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Nimbus.Services;

/// <summary>
/// Seasonal themes. Recolours the shared brushes in App.xaml, so every screen updates live.
/// "Auto" picks Winter in Dec-Feb and Autumn the rest of the year.
/// </summary>
public static class ThemeManager
{
    public static readonly IReadOnlyList<string> Choices = new[] { "Auto", "Spring", "Summer", "Autumn", "Winter" };

    /// <summary>"Spring", "Summer", "Autumn" or "Winter" (the resolved theme in use).</summary>
    public static string Current { get; private set; } = "Autumn";

    public static bool IsWinter => Current == "Winter";

    /// <summary>What drifts across the background this season, for the Settings toggle.</summary>
    public static string ParticleTitle => Current switch
    {
        "Spring" => "Cherry blossoms",
        "Summer" => "Fireflies",
        "Winter" => "Snowfall",
        _ => "Falling leaves",
    };

    public static string ParticleHint => Current switch
    {
        "Spring" => "Pink petals drifting down behind the app.",
        "Summer" => "Warm fireflies glowing softly behind the app.",
        "Winter" => "Gentle snow falling behind the app.",
        _ => "Slow autumn leaves drifting behind the app.",
    };

    /// <summary>Glow colour for the line next to the side rail.</summary>
    public static Color RailGlow => Current switch
    {
        "Spring" => C("#FF9EC7"),
        "Summer" => C("#FFD447"),
        "Winter" => C("#7FD3FF"),
        _ => C("#E07A3F"),
    };

    public static event Action? Changed;

    private sealed record Palette(
        string Bg, string Panel, string Card, string CardHover, string Border, string Text, string SubText,
        string Pop, string PopText, string[] PopGradient, string[] RailBg, string[] RailLine,
        string RailIcon, string RailSelected, string RailHover);

    private static readonly Palette Autumn = new(
        Bg: "#110E0D", Panel: "#181412", Card: "#201A17", CardHover: "#2A221E", Border: "#362B24",
        Text: "#F4EDE7", SubText: "#A6978B",
        Pop: "#FFB547", PopText: "#1A1005", PopGradient: new[] { "#FFD15C", "#FF8A3D" },
        RailBg: new[] { "#4A2314", "#35180F", "#22110C" },
        RailLine: new[] { "#00E07A3F", "#CCE07A3F", "#99F2B45C", "#00F2B45C" },
        RailIcon: "#D9B9A0", RailSelected: "#33FFB547", RailHover: "#22FFE2C2");

    private static readonly Palette Winter = new(
        Bg: "#0B1017", Panel: "#111823", Card: "#172130", CardHover: "#1E2A3D", Border: "#26354A",
        Text: "#EEF4FA", SubText: "#8FA3B8",
        Pop: "#9BE3FF", PopText: "#04121F", PopGradient: new[] { "#D4F4FF", "#5CB8FF" },
        RailBg: new[] { "#1F3C5E", "#162B45", "#0D1A2B" },
        RailLine: new[] { "#007FD3FF", "#CC7FD3FF", "#99E6F6FF", "#00E6F6FF" },
        RailIcon: "#B9D4EA", RailSelected: "#3399E3FF", RailHover: "#22E0F2FF");

    private static readonly Palette Spring = new(
        Bg: "#0E1210", Panel: "#141A17", Card: "#1A221E", CardHover: "#222C27", Border: "#2D3A33",
        Text: "#F2F7F3", SubText: "#9CB0A3",
        Pop: "#FF9EC7", PopText: "#2A0614", PopGradient: new[] { "#FFC6DE", "#FF7FB0" },
        RailBg: new[] { "#2E5A3E", "#1F422D", "#12291C" },
        RailLine: new[] { "#00FF9EC7", "#CCFF9EC7", "#99FFE0EC", "#00FFE0EC" },
        RailIcon: "#C6E6D1", RailSelected: "#33FF9EC7", RailHover: "#22F0FFF4");

    private static readonly Palette Summer = new(
        Bg: "#0B0F13", Panel: "#11171E", Card: "#172029", CardHover: "#1F2A36", Border: "#2A3745",
        Text: "#F3F7FA", SubText: "#96A8B8",
        Pop: "#FFD447", PopText: "#2A1A00", PopGradient: new[] { "#FFE98A", "#FFB21F" },
        RailBg: new[] { "#0F6070", "#0B4654", "#072C36" },
        RailLine: new[] { "#00FFD447", "#CCFFD447", "#99FFF1B8", "#00FFF1B8" },
        RailIcon: "#BFE6EC", RailSelected: "#33FFD447", RailHover: "#22E0FBFF");

    public static string Resolve(string choice) => choice switch
    {
        "Spring" or "Summer" or "Autumn" or "Winter" => choice,
        _ => DateTime.Now.Month switch
        {
            3 or 4 or 5 => "Spring",
            6 or 7 or 8 => "Summer",
            9 or 10 or 11 => "Autumn",
            _ => "Winter",
        },
    };

    private static bool _allLive;

    /// <summary>
    /// Applies a theme choice ("Auto", "Autumn" or "Winter"). Returns false if some colours were
    /// locked by WPF and a restart is needed to finish switching.
    /// </summary>
    public static bool Apply(string choice)
    {
        _allLive = true;
        Current = Resolve(choice);
        var p = Current switch { "Spring" => Spring, "Summer" => Summer, "Winter" => Winter, _ => Autumn };
        var res = Application.Current.Resources;

        Solid(res, "Bg", p.Bg);
        Solid(res, "Panel", p.Panel);
        Solid(res, "Card", p.Card);
        Solid(res, "CardHover", p.CardHover);
        Solid(res, "Border", p.Border);
        Solid(res, "Text", p.Text);
        Solid(res, "SubText", p.SubText);
        Solid(res, "Pop", p.Pop);
        Solid(res, "PopText", p.PopText);
        Solid(res, "RailIcon", p.RailIcon);
        Solid(res, "RailSelected", p.RailSelected);
        Solid(res, "RailHover", p.RailHover);
        Gradient(res, "PopGradient", p.PopGradient);
        Gradient(res, "RailBg", p.RailBg);
        Gradient(res, "RailLine", p.RailLine);

        Changed?.Invoke();
        return _allLive;
    }

    private static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static void Solid(ResourceDictionary res, string key, string hex)
    {
        if (res[key] is SolidColorBrush { IsFrozen: false } brush) brush.Color = C(hex);
        else { res[key] = new SolidColorBrush(C(hex)); _allLive = false; } // frozen: new screens pick it up
    }

    private static void Gradient(ResourceDictionary res, string key, string[] hexes)
    {
        if (res[key] is LinearGradientBrush { IsFrozen: false } brush && brush.GradientStops.Count == hexes.Length)
        {
            for (int i = 0; i < hexes.Length; i++) brush.GradientStops[i].Color = C(hexes[i]);
            return;
        }
        if (res[key] is LinearGradientBrush old)
        {
            var copy = old.Clone();
            for (int i = 0; i < Math.Min(hexes.Length, copy.GradientStops.Count); i++)
                copy.GradientStops[i].Color = C(hexes[i]);
            res[key] = copy;
            _allLive = false;
        }
    }
}
