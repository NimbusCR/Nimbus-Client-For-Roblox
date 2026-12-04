using System;
using System.Collections.Generic;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Nimbus.Services;

/// <summary>
/// Themes (the four seasons plus the special ones in ThemeCatalog). Recolours the shared brushes
/// in App.axaml, so every screen updates live. "Auto" follows the calendar's season.
/// Also owns the optional background picture.
/// </summary>
public static class ThemeManager
{
    public static IReadOnlyList<string> Choices => ThemeCatalog.Names;

    /// <summary>The theme in use right now ("Auto" already turned into a season).</summary>
    public static ThemeInfo Info { get; private set; } = ThemeCatalog.Resolve("Autumn");

    /// <summary>Name of the theme in use ("Autumn", "Galaxy", ...).</summary>
    public static string Current => Info.Name;

    public static bool IsWinter => Current == "Winter";

    /// <summary>What drifts across the background, for the Settings toggle.</summary>
    public static string ParticleTitle => Info.ParticleTitle;
    public static string ParticleHint => Info.ParticleHint;

    /// <summary>Glow colour for the line next to the side rail.</summary>
    public static Color RailGlow => C(Info.RailGlow);

    public static event Action? Changed;

    /// <summary>
    /// Applies a theme choice ("Auto", "Autumn", "Galaxy", ...). Returns false if some colours were
    /// locked and a restart is needed to finish switching (never on Mac: every colour is live).
    /// </summary>
    public static bool Apply(string choice)
    {
        Info = ThemeCatalog.Resolve(choice);
        var p = Info.Palette;
        var res = Application.Current!.Resources;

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
        return true;
    }

    // ---------------- Background picture ----------------

    /// <summary>Where Nimbus keeps its copy of the picture you chose.</summary>
    public static string BackgroundFolder => Path.Combine(Paths.Root, "Backgrounds");

    /// <summary>Fires when the background picture or its brightness changes.</summary>
    public static event Action? BackgroundChanged;

    public static void RaiseBackgroundChanged() => BackgroundChanged?.Invoke();

    /// <summary>
    /// Copies the picture into Nimbus's own folder (so it keeps working if you move or delete the
    /// original) and returns the copy's path.
    /// </summary>
    public static string ImportBackground(string sourcePath)
    {
        Directory.CreateDirectory(BackgroundFolder);
        foreach (var old in Directory.GetFiles(BackgroundFolder))
        {
            try { File.Delete(old); } catch { /* in use: harmless, it gets replaced next time */ }
        }
        var target = Path.Combine(BackgroundFolder, $"background-{DateTime.Now:yyyyMMddHHmmss}{Path.GetExtension(sourcePath).ToLowerInvariant()}");
        File.Copy(sourcePath, target, overwrite: true);
        return target;
    }

    public static Color C(string hex) => Color.Parse(hex);

    // Screens use {DynamicResource ...}, so swapping the brush recolours them straight away.
    private static void Solid(IResourceDictionary res, string key, string hex) => res[key] = new SolidColorBrush(C(hex));

    private static void Gradient(IResourceDictionary res, string key, string[] hexes)
    {
        if (res[key] is not LinearGradientBrush old) return;
        var copy = new LinearGradientBrush { StartPoint = old.StartPoint, EndPoint = old.EndPoint };
        for (int i = 0; i < old.GradientStops.Count; i++)
            copy.GradientStops.Add(new GradientStop(i < hexes.Length ? C(hexes[i]) : old.GradientStops[i].Color, old.GradientStops[i].Offset));
        res[key] = copy;
    }
}
