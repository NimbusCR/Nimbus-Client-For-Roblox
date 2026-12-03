using System.Collections.Generic;
using System.Linq;

namespace Nimbus.Tweaks;

/// <summary>
/// Every tweak the app offers. Each one only uses flags that are on Roblox's
/// FastFlag allowlist - anything else would be silently ignored by the client.
/// To add a tweak, add an entry here; the UI builds itself from this list.
/// </summary>
public static class TweakCatalog
{
    private static Dictionary<string, string> F(params (string Key, string Value)[] flags) =>
        flags.ToDictionary(f => f.Key, f => f.Value);

    public static readonly IReadOnlyList<Tweak> All = new List<Tweak>
    {
        // ---------------- Rendering ----------------
        Tweak.Choice("renderer", "Rendering", "Graphics engine",
            "Which graphics API Roblox draws with. Try Vulkan or Direct3D 11 if you get stutters or crashes.",
            new[]
            {
                TweakOption.Default(),
                new TweakOption("Direct3D 11", F(("FFlagDebugGraphicsPreferD3D11", "True"))),
                new TweakOption("Vulkan",      F(("FFlagDebugGraphicsPreferVulkan", "True"))),
                new TweakOption("OpenGL",      F(("FFlagDebugGraphicsPreferOpenGL", "True"))),
            }),

        Tweak.Toggle("gray_sky", "Rendering", "Gray sky",
            "Replaces the skybox with flat gray. Cleaner look and slightly less to draw.",
            F(("FFlagDebugSkyGray", "True"))),

        Tweak.Toggle("pause_voxelizer", "Rendering", "Freeze lighting updates",
            "Stops the lighting system from recalculating. Can give a noticeable FPS boost.",
            F(("DFFlagDebugPauseVoxelizer", "True")),
            warning: "Shadows and lighting may look wrong in some games."),

        // ---------------- Display ----------------
        Tweak.Choice("texture_quality", "Display", "Texture quality",
            "Forces texture resolution regardless of the in-game graphics slider.",
            new[]
            {
                TweakOption.Default(),
                Texture("Lowest", 0),
                Texture("Low", 1),
                Texture("Medium", 2),
                Texture("High", 3),
            }),

        Tweak.Choice("msaa", "Display", "Anti-aliasing",
            "Smooths jagged edges. Higher looks better but costs FPS.",
            new[]
            {
                TweakOption.Default(),
                new TweakOption("Off", F(("FIntDebugForceMSAASamples", "1"))),
                new TweakOption("2x",  F(("FIntDebugForceMSAASamples", "2"))),
                new TweakOption("4x",  F(("FIntDebugForceMSAASamples", "4"))),
                new TweakOption("8x",  F(("FIntDebugForceMSAASamples", "8"))),
            }),

        Tweak.Toggle("disable_dpi", "Display", "Ignore Windows display scaling",
            "Renders at your monitor's real resolution instead of the scaled one. Sharper, but the UI gets smaller.",
            F(("DFFlagDisableDPIScale", "True"))),

        Tweak.Toggle("exclusive_fullscreen", "Display", "Exclusive fullscreen (Alt+Enter)",
            "Makes Alt+Enter use true exclusive fullscreen, which can lower input lag.",
            F(("FFlagHandleAltEnterFullscreenManually", "False"))),

        // ---------------- Performance ----------------
        Tweak.Choice("quality_lock", "Performance", "Lock graphics quality",
            "Pins the graphics level so Roblox stops changing it on its own. 1 is the lowest, 21 the highest.",
            new[] { TweakOption.Default() }
                .Concat(Enumerable.Range(1, 21).Select(i =>
                    new TweakOption($"Level {i}", F(("DFIntDebugFRMQualityLevelOverride", i.ToString())))))
                .ToArray()),

        Tweak.Choice("grass", "Performance", "Grass",
            "How far away terrain grass is drawn.",
            new[]
            {
                TweakOption.Default("Normal"),
                new TweakOption("Short", F(("FIntFRMMinGrassDistance", "0"), ("FIntFRMMaxGrassDistance", "50"))),
                new TweakOption("None",  F(("FIntFRMMinGrassDistance", "0"), ("FIntFRMMaxGrassDistance", "0"))),
            }),

        Tweak.Toggle("low_mesh_detail", "Performance", "Low-detail unions",
            "Always draws unions and CSG parts at their simplest level. Big help in build-heavy games.",
            F(("DFIntCSGLevelOfDetailSwitchingDistance", "0"),
              ("DFIntCSGLevelOfDetailSwitchingDistanceL12", "0"),
              ("DFIntCSGLevelOfDetailSwitchingDistanceL23", "0"),
              ("DFIntCSGLevelOfDetailSwitchingDistanceL34", "0"))),

        // ---------------- System (Windows-side, no FastFlags) ----------------
        // These have no flags; GameLauncher/SystemTweaks read the selection by id.
        Tweak.Toggle(SystemIds.HighPriority, "System", "High CPU priority",
            "Tells Windows to give Roblox the CPU first, ahead of background apps. Helps most on 4-6 core CPUs.",
            NoFlags),

        Tweak.Toggle(SystemIds.HighPerformanceGpu, "System", "Use my fastest graphics card",
            "Forces Windows to run Roblox on your dedicated GPU. Big boost on gaming laptops that default to the built-in one.",
            NoFlags),

        Tweak.Toggle(SystemIds.DisableFullscreenOptimizations, "System", "Disable fullscreen optimizations",
            "Turns off a Windows feature that can add input lag and stutter in fullscreen.",
            NoFlags),
    };

    // A property (not a field) so it is valid while the static list above is being built.
    private static IReadOnlyDictionary<string, string> NoFlags => new Dictionary<string, string>();

    private static TweakOption Texture(string label, int level) =>
        new(label, F(("DFFlagTextureQualityOverrideEnabled", "True"),
                     ("DFIntTextureQualityOverride", level.ToString())));

    /// <summary>One-click presets: tweak id -> option label.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Presets =
        new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            // Turns every tweak off: plain Roblox, no fast flags or system tweaks.
            ["None"] = new Dictionary<string, string>(),
            ["Max FPS"] = new Dictionary<string, string>
            {
                ["texture_quality"] = "Lowest",
                ["msaa"] = "Off",
                ["quality_lock"] = "Level 1",
                ["grass"] = "None",
                ["low_mesh_detail"] = "On",
                ["gray_sky"] = "On",
                [SystemIds.HighPriority] = "On",
                [SystemIds.HighPerformanceGpu] = "On",
                [SystemIds.DisableFullscreenOptimizations] = "On",
            },
            ["Balanced"] = new Dictionary<string, string>
            {
                ["texture_quality"] = "Medium",
                ["msaa"] = "2x",
                ["grass"] = "Short",
                [SystemIds.HighPerformanceGpu] = "On",
            },
            ["Best looking"] = new Dictionary<string, string>
            {
                ["texture_quality"] = "High",
                ["msaa"] = "8x",
                ["quality_lock"] = "Level 21",
                [SystemIds.HighPerformanceGpu] = "On",
            },
        };

    /// <summary>Turns a preset into selections (tweak id -> option index). Unknown name = null.</summary>
    public static Dictionary<string, int>? SelectionsForPreset(string presetName)
    {
        if (!Presets.TryGetValue(presetName, out var preset)) return null;
        var result = new Dictionary<string, int>();
        foreach (var tweak in All)
        {
            if (!preset.TryGetValue(tweak.Id, out var label)) continue;
            var index = tweak.Options.ToList().FindIndex(o => o.Label == label);
            if (index > 0) result[tweak.Id] = index;
        }
        return result;
    }

    /// <summary>Builds the final ClientAppSettings.json contents from the user's selections.</summary>
    public static Dictionary<string, string> BuildFlags(IReadOnlyDictionary<string, int> selections)
    {
        var flags = new Dictionary<string, string>();
        foreach (var tweak in All)
        {
            if (!selections.TryGetValue(tweak.Id, out var index)) continue;
            if (index < 0 || index >= tweak.Options.Count) continue;
            foreach (var (key, value) in tweak.Options[index].Flags)
                flags[key] = value;
        }
        return flags;
    }
}

/// <summary>Ids of the Windows-side tweaks (no FastFlags).</summary>
public static class SystemIds
{
    public const string HighPriority = "sys_high_priority";
    public const string HighPerformanceGpu = "sys_gpu_high_perf";
    public const string DisableFullscreenOptimizations = "sys_no_fso";
}
