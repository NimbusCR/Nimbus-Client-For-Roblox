using System;
using System.Threading;

namespace Nimbus.Services;

/// <summary>
/// Lets several Roblox windows run at once (for alts). Roblox checks a named "singleton"
/// object at startup and closes other copies if it can't create it; Nimbus creates and
/// holds those objects first, so every Roblox window thinks it's the only one.
/// Must be on before the first Roblox window opens. Roblox can change this at any time.
/// </summary>
public static class MultiInstance
{
    private static Mutex? _mutex;
    private static EventWaitHandle? _event;

    public static bool IsActive => _mutex is not null;

    public static void Apply(bool enabled)
    {
        if (enabled) Enable();
        else Disable();
    }

    private static void Enable()
    {
        if (IsActive) return;
        try
        {
            _mutex = new Mutex(initiallyOwned: true, "ROBLOX_singletonMutex", out bool created);
            if (!created) Paths.Log("Multi-instance: Roblox was already open; close all Roblox windows first for this to work.");
        }
        catch (Exception ex)
        {
            Paths.Log($"Multi-instance mutex failed: {ex.Message}");
        }

        try
        {
            _event = new EventWaitHandle(false, EventResetMode.ManualReset, "ROBLOX_singletonEvent");
        }
        catch (Exception ex)
        {
            Paths.Log($"Multi-instance event failed: {ex.Message}");
        }
    }

    private static void Disable()
    {
        try { _mutex?.ReleaseMutex(); } catch { /* not owned */ }
        _mutex?.Dispose();
        _event?.Dispose();
        _mutex = null;
        _event = null;
    }
}
