using System;
using System.Collections.Generic;
using System.Linq;

namespace Nimbus.Services;

// NOTE: this file is identical in the Windows app (Services/ThemeCatalog.cs) and the Mac app
// (NimbusMac/Services/ThemeCatalog.cs). It's plain data, so a change here should be copied there.

/// <summary>What drifts across the background behind the app.</summary>
public enum ParticleStyle { Leaves, Petals, Snow, Fireflies, Embers, Hearts, Rain, Stars }

/// <summary>Every colour ThemeManager pushes into the app's shared brushes.</summary>
public sealed record ThemePalette(
    string Bg, string Panel, string Card, string CardHover, string Border, string Text, string SubText,
    string Pop, string PopText, string[] PopGradient, string[] RailBg, string[] RailLine,
    string RailIcon, string RailSelected, string RailHover);

/// <summary>A theme: its colours, its background effect, and the text Settings shows for it.</summary>
public sealed record ThemeInfo(
    string Name, string Tagline, ThemePalette Palette, string RailGlow,
    ParticleStyle Particles, string[] ParticleColors, string ParticleTitle, string ParticleHint);

/// <summary>
/// All built-in themes. These are original colour schemes: no characters, logos or artwork from
/// any show or brand (those are copyrighted). People who want a character can set their own
/// picture as the background in Customizations.
/// </summary>
public static class ThemeCatalog
{
    /// <summary>Builds a palette. The rail line fades in and out using the two line colours.</summary>
    private static ThemePalette P(
        string bg, string panel, string card, string cardHover, string border, string text, string sub,
        string pop, string popText, string grad1, string grad2,
        string rail1, string rail2, string rail3, string line1, string line2, string railIcon, string railHover)
        => new(bg, panel, card, cardHover, border, text, sub, pop, popText,
               new[] { grad1, grad2 }, new[] { rail1, rail2, rail3 },
               new[] { "#00" + line1[1..], "#CC" + line1[1..], "#99" + line2[1..], "#00" + line2[1..] },
               railIcon, "#33" + pop[1..], railHover);

    public static readonly IReadOnlyList<ThemeInfo> All = new[]
    {
        // ---------------- The four seasons ----------------
        new ThemeInfo("Spring", "Cherry blossoms on green",
            P("#0E1210", "#141A17", "#1A221E", "#222C27", "#2D3A33", "#F2F7F3", "#9CB0A3",
              "#FF9EC7", "#2A0614", "#FFC6DE", "#FF7FB0", "#2E5A3E", "#1F422D", "#12291C",
              "#FF9EC7", "#FFE0EC", "#C6E6D1", "#22F0FFF4"),
            "#FF9EC7", ParticleStyle.Petals, new[] { "#FFC6DE", "#FFB0D0", "#F79FC4", "#FFE0EC" },
            "Cherry blossoms", "Pink petals drifting down behind the app."),

        new ThemeInfo("Summer", "Fireflies by the sea",
            P("#0B0F13", "#11171E", "#172029", "#1F2A36", "#2A3745", "#F3F7FA", "#96A8B8",
              "#FFD447", "#2A1A00", "#FFE98A", "#FFB21F", "#0F6070", "#0B4654", "#072C36",
              "#FFD447", "#FFF1B8", "#BFE6EC", "#22E0FBFF"),
            "#FFD447", ParticleStyle.Fireflies, new[] { "#FFD447" },
            "Fireflies", "Warm fireflies glowing softly behind the app."),

        new ThemeInfo("Autumn", "Falling maple leaves",
            P("#110E0D", "#181412", "#201A17", "#2A221E", "#362B24", "#F4EDE7", "#A6978B",
              "#FFB547", "#1A1005", "#FFD15C", "#FF8A3D", "#4A2314", "#35180F", "#22110C",
              "#E07A3F", "#F2B45C", "#D9B9A0", "#22FFE2C2"),
            "#E07A3F", ParticleStyle.Leaves, Array.Empty<string>(),
            "Falling leaves", "Slow autumn leaves drifting behind the app."),

        new ThemeInfo("Winter", "Soft snowfall",
            P("#0B1017", "#111823", "#172130", "#1E2A3D", "#26354A", "#EEF4FA", "#8FA3B8",
              "#9BE3FF", "#04121F", "#D4F4FF", "#5CB8FF", "#1F3C5E", "#162B45", "#0D1A2B",
              "#7FD3FF", "#E6F6FF", "#B9D4EA", "#22E0F2FF"),
            "#7FD3FF", ParticleStyle.Snow, new[] { "#FFFFFF" },
            "Snowfall", "Gentle snow falling behind the app."),

        // ---------------- Special themes ----------------
        new ThemeInfo("Midnight Tokyo", "Neon signs on a rainy night",
            P("#0C0A14", "#12101C", "#191626", "#221E33", "#2E2942", "#F2EEFA", "#9E97B5",
              "#FF5C7A", "#23040C", "#FF8FA3", "#FF3D6B", "#3A1F4D", "#26153A", "#140C22",
              "#FF5C7A", "#FFB0C0", "#D4C6EA", "#22F2E6FF"),
            "#FF5C7A", ParticleStyle.Fireflies, new[] { "#FF5C7A", "#FFB547", "#7FB8FF", "#C77DFF" },
            "City lights", "Blurry neon lights floating behind the app."),

        new ThemeInfo("Void", "Pure black with a violet edge",
            P("#050507", "#0A0A0F", "#101017", "#17171F", "#22222D", "#ECEAF5", "#8A87A0",
              "#A78BFA", "#120A26", "#C4B5FD", "#7C5CF0", "#1A1530", "#110E20", "#08070F",
              "#A78BFA", "#E0D6FF", "#BDB5D9", "#22E8E0FF"),
            "#A78BFA", ParticleStyle.Stars, new[] { "#A78BFA", "#E0D6FF", "#6D5BD0" },
            "Distant stars", "A few faint stars twinkling in the dark."),

        new ThemeInfo("Frostbite", "Icy cyan and a blizzard",
            P("#070F14", "#0C161D", "#111F28", "#172A35", "#1F3846", "#EAF8FF", "#86A9BA",
              "#5CF0FF", "#021A1F", "#BFFAFF", "#2EC8E6", "#0F4A5C", "#0A3443", "#06202A",
              "#5CF0FF", "#D9FDFF", "#B5E3EE", "#22D9FDFF"),
            "#5CF0FF", ParticleStyle.Snow, new[] { "#E6FCFF" },
            "Blizzard", "Icy snow blowing past behind the app."),

        new ThemeInfo("Emerald Shadow", "Dark forest, green spirit light",
            P("#060D0A", "#0B1510", "#101D16", "#16271E", "#1E3529", "#EAF7EF", "#8DAD9A",
              "#34E89E", "#03200F", "#8DFFC8", "#12B76A", "#0E3B26", "#0A2A1B", "#061A11",
              "#34E89E", "#B8FFD9", "#B5DEC6", "#22D9FFE9"),
            "#34E89E", ParticleStyle.Fireflies, new[] { "#34E89E", "#8DFFC8", "#12B76A" },
            "Spirit wisps", "Green wisps of light drifting in the shadows."),

        new ThemeInfo("Galaxy", "Purple nebula full of stars",
            P("#0A0716", "#110C22", "#18112F", "#21183E", "#2E2352", "#F3EEFF", "#A399C7",
              "#E879F9", "#2A0530", "#F5B4FF", "#9B5CFF", "#3B1A6B", "#26124A", "#140A2B",
              "#E879F9", "#9BD1FF", "#D2C4F2", "#22F0E6FF"),
            "#E879F9", ParticleStyle.Stars, new[] { "#FFFFFF", "#9BD1FF", "#E879F9", "#FFE39B" },
            "Starfield", "Stars of every colour twinkling behind the app."),

        new ThemeInfo("Bloodmoon", "Deep red under a red moon",
            P("#0E0606", "#160A0A", "#1E0E0E", "#291313", "#3A1B1B", "#F8ECEC", "#B39494",
              "#FF3B3B", "#210303", "#FF7A6B", "#C8102E", "#4A0E12", "#33090C", "#1C0507",
              "#FF3B3B", "#FF9C8F", "#E0B3B3", "#22FFE0E0"),
            "#FF3B3B", ParticleStyle.Rain, new[] { "#FF3B3B", "#C8102E", "#FF7A6B" },
            "Crimson rain", "Thin red rain falling under the blood moon."),

        new ThemeInfo("Crimson Shrine", "Red and gold, like an old shrine",
            P("#120909", "#1A0D0C", "#231211", "#2E1817", "#40221F", "#FBF0E6", "#BFA092",
              "#F2C14E", "#231802", "#FFE08A", "#E0A21B", "#6B1414", "#4A0E0E", "#2A0808",
              "#E03131", "#F2C14E", "#E8C2B0", "#22FFEBD6"),
            "#E03131", ParticleStyle.Petals, new[] { "#E03131", "#F2C14E", "#FFD6D6", "#B91C1C" },
            "Shrine petals", "Red and gold petals drifting past the shrine."),

        new ThemeInfo("Aurora", "Northern lights over the ice",
            P("#050D12", "#0A151C", "#0F1E27", "#152833", "#1D3744", "#E9FBF7", "#88AEB0",
              "#4FFFB0", "#032016", "#A6FFE0", "#3BB8FF", "#0E4A4A", "#123056", "#0C1530",
              "#4FFFB0", "#B794FF", "#B4E2DA", "#22DFFFF6"),
            "#4FFFB0", ParticleStyle.Fireflies, new[] { "#4FFFB0", "#3BB8FF", "#B794FF" },
            "Northern lights", "Green, blue and violet glows shimmering behind the app."),

        new ThemeInfo("Cursed Flame", "Black and crimson anime energy",
            P("#0B0505", "#130808", "#1B0B0B", "#261010", "#381717", "#FAEEEA", "#B5948C",
              "#FF4D2E", "#210602", "#FF9A3D", "#E0142B", "#3D0A0A", "#2A0707", "#150404",
              "#FF4D2E", "#FFB13D", "#E6B8AE", "#22FFE2D9"),
            "#FF4D2E", ParticleStyle.Embers, new[] { "#FF4D2E", "#FF9A3D", "#FFD15C", "#E0142B" },
            "Rising embers", "Glowing embers rising like cursed energy."),

        new ThemeInfo("Kawaii Pink", "Cute pastel pink",
            P("#170B12", "#200F19", "#2A1422", "#361A2C", "#4A2440", "#FFF0F7", "#C79FB5",
              "#FF8FCB", "#2E0619", "#FFC2E2", "#FF6FB5", "#6B2A52", "#4F1D3D", "#2E1024",
              "#FF8FCB", "#FFFFFF", "#F2C7DE", "#22FFE6F3"),
            "#FF8FCB", ParticleStyle.Hearts, new[] { "#FF8FCB", "#FFC2E2", "#FFFFFF", "#D9B8FF" },
            "Floating hearts", "Little hearts drifting behind the app."),

        new ThemeInfo("Neon City", "Cyberpunk magenta and cyan",
            P("#07060F", "#0D0B1A", "#131026", "#1B1734", "#282247", "#F0F4FF", "#9097BF",
              "#00F0FF", "#001A1F", "#7CF9FF", "#FF2BD6", "#3A0F5C", "#250A3D", "#120520",
              "#FF2BD6", "#00F0FF", "#C9C4F2", "#22E6F9FF"),
            "#FF2BD6", ParticleStyle.Rain, new[] { "#FF2BD6", "#00F0FF", "#B388FF" },
            "Neon rain", "Bright neon rain streaking down behind the app."),

        new ThemeInfo("Sakura Night", "Pink blossoms under the moon",
            P("#0A0C16", "#10131F", "#161A2A", "#1E2336", "#2A3048", "#F5F2FA", "#9EA2BF",
              "#FFA6C9", "#2A0716", "#FFD1E3", "#FF7EB0", "#2B2550", "#1C1A3A", "#0F0F22",
              "#FFA6C9", "#FFE6F0", "#D2CDEA", "#22FFEAF3"),
            "#FFA6C9", ParticleStyle.Petals, new[] { "#FFD1E3", "#FFA6C9", "#FFE6F0", "#F48FB8" },
            "Night blossoms", "Pink petals drifting through the night."),
    };

    /// <summary>The names shown in pickers: "Auto" first, then every theme.</summary>
    public static readonly IReadOnlyList<string> Names = new[] { "Auto" }.Concat(All.Select(t => t.Name)).ToArray();

    public static ThemeInfo? Find(string? name) => All.FirstOrDefault(t => t.Name == name);

    /// <summary>"Auto" (or anything unknown) becomes the season for today's date.</summary>
    public static ThemeInfo Resolve(string? choice) => Find(choice) ?? Find(DateTime.Now.Month switch
    {
        3 or 4 or 5 => "Spring",
        6 or 7 or 8 => "Summer",
        9 or 10 or 11 => "Autumn",
        _ => "Winter",
    })!;
}
