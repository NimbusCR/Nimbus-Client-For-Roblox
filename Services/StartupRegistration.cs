using System;
using Microsoft.Win32;

namespace Nimbus.Services;

/// <summary>"Start with Windows": a per-user Run entry that opens Nimbus minimized to the tray.</summary>
public static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Nimbus";

    public static void Apply(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled) key.SetValue(ValueName, $"\"{Paths.Executable}\" --minimized");
            else key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        catch (Exception ex)
        {
            Paths.Log($"Start with Windows failed: {ex.Message}");
        }
    }
}
