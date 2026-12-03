using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.Win32;
using Nimbus.Tweaks;

namespace Nimbus.Services;

/// <summary>
/// Windows-side optimizations. Nothing here touches the Roblox client itself: they're the same
/// per-app settings you could flip in Windows' Graphics settings / exe Properties dialog.
/// </summary>
public static class SystemTweaks
{
    private const string GpuKey = @"Software\Microsoft\DirectX\UserGpuPreferences";
    private const string CompatKey = @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";
    private const string NoFsoFlag = "~ DISABLEDXMAXIMIZEDWINDOWEDMODE";

    private static bool On(IReadOnlyDictionary<string, int> selections, string id) =>
        selections.TryGetValue(id, out var i) && i == 1;

    /// <summary>Applied before Roblox starts (these are keyed by exe path, which changes each version).</summary>
    public static void ApplyBeforeLaunch(string exePath, IReadOnlyDictionary<string, int> selections)
    {
        try
        {
            using var gpu = Registry.CurrentUser.CreateSubKey(GpuKey);
            if (On(selections, SystemIds.HighPerformanceGpu)) gpu.SetValue(exePath, "GpuPreference=2;");
            else gpu.DeleteValue(exePath, throwOnMissingValue: false);

            using var compat = Registry.CurrentUser.CreateSubKey(CompatKey);
            if (On(selections, SystemIds.DisableFullscreenOptimizations)) compat.SetValue(exePath, NoFsoFlag);
            else compat.DeleteValue(exePath, throwOnMissingValue: false);
        }
        catch (Exception ex)
        {
            Paths.Log($"System tweaks failed: {ex.Message}");
        }
    }

    /// <summary>Applied once the Roblox process exists.</summary>
    public static void ApplyAfterLaunch(Process process, IReadOnlyDictionary<string, int> selections)
    {
        if (!On(selections, SystemIds.HighPriority)) return;

        // Roblox can take a moment to settle; retry briefly in the background.
        _ = Task.Run(async () =>
        {
            for (int i = 0; i < 10; i++)
            {
                try
                {
                    if (process.HasExited) return;
                    process.PriorityClass = ProcessPriorityClass.High;
                    Paths.Log("Set Roblox to high priority");
                    return;
                }
                catch (Exception ex)
                {
                    Paths.Log($"Priority attempt {i + 1} failed: {ex.Message}");
                }
                await Task.Delay(1000);
            }
        });
    }

    /// <summary>Removes the registry entries for an old version folder that's being deleted.</summary>
    public static void Cleanup(string exePath)
    {
        try
        {
            using var gpu = Registry.CurrentUser.OpenSubKey(GpuKey, writable: true);
            gpu?.DeleteValue(exePath, throwOnMissingValue: false);
            using var compat = Registry.CurrentUser.OpenSubKey(CompatKey, writable: true);
            compat?.DeleteValue(exePath, throwOnMissingValue: false);
        }
        catch { /* best effort */ }
    }
}
