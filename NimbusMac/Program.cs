using System;
using Avalonia;
using Avalonia.Controls;

namespace Nimbus;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // If Nimbus ever crashes, write the reason to nimbus.log first. macOS's crash report
        // can't show which part of Nimbus failed, but this can.
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Services.Paths.Log($"CRASH: {e.ExceptionObject}");

        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
        }
        catch (Exception ex)
        {
            Services.Paths.Log($"CRASH during startup: {ex}");
            throw;
        }
    }

    // Also used by the Avalonia designer.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new MacOSPlatformOptions { ShowInDock = true })
            .LogToTrace();
}
