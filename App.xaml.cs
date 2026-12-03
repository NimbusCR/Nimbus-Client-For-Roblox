using System;
using System.Linq;
using System.Windows;
using Nimbus.Overlay;
using Nimbus.Services;
using Nimbus.Views;

namespace Nimbus;

public partial class App : Application
{
    private ShellWindow? _shell;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Paths.Ensure();

        DispatcherUnhandledException += (_, args) =>
        {
            Paths.Log($"Unhandled: {args.Exception}");
            MessageBox.Show(args.Exception.Message, "Nimbus", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        // Only one Nimbus at a time: hand this launch (e.g. a Play click) to the running one.
        bool justUpdated = e.Args.Contains("--updated");
        bool restarted = justUpdated || e.Args.Contains("--restarted");
        if (!SingleInstance.TryBecomePrimary(restarted ? 15000 : 0))
        {
            SingleInstance.SendToPrimary(e.Args);
            Shutdown();
            return;
        }

        Updater.CleanupOld();
        PlaytimeStore.Load();

        var settings = SettingsStore.Load();
        AppState.Settings = settings;
        ThemeManager.Apply(settings.Theme);
        MultiInstance.Apply(settings.MultiInstance);
        StartupRegistration.Apply(settings.StartWithWindows);

        // The main window is the hub for everything (tray, hotkeys, friends, Discord...);
        // it hides instead of closing, and the app exits from the tray menu.
        _shell = new ShellWindow(settings);
        MainWindow = _shell;

        SingleInstance.Listen(HandleArgs);
        HandleArgs(e.Args);                  // show a window first...
        OverlayManager.Initialize(settings); // ...then start the "quit when idle" checks

        if (justUpdated)
            ToastWindow.Notify($"Nimbus updated to {Updater.CurrentVersionText}", "Enjoy the new stuff!");
    }

    /// <summary>Handles a launch: from the start menu, a Play click on roblox.com, or Start with Windows.</summary>
    private void HandleArgs(string[] args)
    {
        var link = args.FirstOrDefault(a =>
            a.StartsWith("roblox-player:", StringComparison.OrdinalIgnoreCase) ||
            a.StartsWith("roblox:", StringComparison.OrdinalIgnoreCase));

        if (link is not null)
        {
            var launch = new LaunchWindow(AppState.Settings, link);
            launch.Closed += (_, _) =>
            {
                if (launch.Succeeded) _shell?.NotifyExternalLaunch(link);
                _shell?.RefreshMyGames();
                Dispatcher.InvokeAsync(OverlayManager.ExitIfIdle);
            };
            launch.Show();
            return;
        }

        if (!args.Contains("--minimized")) _shell?.ShowAndActivate();
    }

    /// <summary>Restarts Nimbus (used to finish a theme switch).</summary>
    public static void Restart()
    {
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Paths.Executable, "--restarted") { UseShellExecute = false });
        Current.Shutdown();
    }

    /// <summary>Restarts Nimbus as administrator (Windows asks first). Needed for the FPS counter.</summary>
    public static void RestartAsAdmin()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Paths.Executable, "--restarted")
            {
                UseShellExecute = true,
                Verb = "runas",
            });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return; // the user said No to the Windows prompt: keep running as-is
        }
        Current.Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _shell?.DisposeServices();
        base.OnExit(e);
    }
}
