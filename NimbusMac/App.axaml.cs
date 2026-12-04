using System;
using System.Diagnostics;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Nimbus.Overlay;
using Nimbus.Services;
using Nimbus.Views;

namespace Nimbus;

public partial class App : Application
{
    private ShellWindow? _shell;

    /// <summary>True once Nimbus is really quitting (so closing windows isn't turned into "hide").</summary>
    public static bool IsQuitting { get; private set; }

    private static IClassicDesktopStyleApplicationLifetime? Desktop =>
        Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        Paths.Ensure();
        Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            Paths.Log($"Unhandled: {e.Exception}");
            ToastWindow.Notify("Something went wrong", e.Exception.Message, seconds: 8);
            e.Handled = true;
        };

        if (Desktop is not { } desktop)
        {
            base.OnFrameworkInitializationCompleted();
            return;
        }

        var args = desktop.Args ?? Array.Empty<string>();
        bool justUpdated = args.Contains("--updated");

        Updater.CleanupOld();
        PlaytimeStore.Load();

        var settings = SettingsStore.Load();
        AppState.Settings = settings;
        ThemeManager.Apply(settings.Theme);
        StartupRegistration.Apply(settings.StartWithWindows);

        // The main window is the hub for everything (menu bar icon, hotkeys, friends, Discord...);
        // it hides instead of closing, and the app quits from the menu bar icon or ⌘Q.
        _shell = new ShellWindow(settings);
        desktop.ShutdownRequested += (_, _) => IsQuitting = true;
        desktop.Exit += (_, _) => _shell?.DisposeServices();

        // roblox:// links from the website, and clicks on the Dock icon while the window is hidden.
        if (TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime activation)
        {
            activation.Activated += (_, e) =>
            {
                if (e is ProtocolActivatedEventArgs { Kind: ActivationKind.OpenUri } link)
                    HandleArgs(new[] { link.Uri.OriginalString });
                else if (e.Kind == ActivationKind.Reopen)
                    _shell?.ShowAndActivate();
            };
        }

        HandleArgs(args);                    // show a window first...
        OverlayManager.Initialize(settings); // ...then start the "quit when idle" checks

        if (justUpdated)
            ToastWindow.Notify($"Nimbus updated to {Updater.CurrentVersionText}", "Enjoy the new stuff!");

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Handles a launch: from the Dock, a Play click on roblox.com, or Open at Login.</summary>
    private void HandleArgs(string[] args)
    {
        var link = args.FirstOrDefault(a =>
            a.StartsWith("roblox-player:", StringComparison.OrdinalIgnoreCase) ||
            a.StartsWith("roblox:", StringComparison.OrdinalIgnoreCase));

        if (link is not null)
        {
            var launch = new LaunchWindow(AppState.Settings, link, fromWebsite: true);
            launch.Closed += (_, _) =>
            {
                if (launch.Succeeded) _shell?.NotifyExternalLaunch(link);
                _shell?.RefreshMyGames();
                Dispatcher.UIThread.Post(OverlayManager.ExitIfIdle);
            };
            launch.Show();
            return;
        }

        if (!args.Contains("--minimized")) _shell?.ShowAndActivate();
    }

    /// <summary>Any normal Nimbus window open (not the overlay or popups)?</summary>
    public static bool AnyMainWindowOpen() =>
        Desktop?.Windows.Any(w => w is not KeystrokeOverlay and not ToastWindow && w.IsVisible) == true;

    public static void Quit()
    {
        IsQuitting = true;
        Desktop?.Shutdown();
    }

    /// <summary>Restarts Nimbus.</summary>
    public static void Restart()
    {
        try
        {
            if (Paths.AppBundle is { } app)
            {
                var psi = new ProcessStartInfo("/usr/bin/open") { UseShellExecute = false };
                foreach (var a in new[] { "-n", app, "--args", "--restarted" }) psi.ArgumentList.Add(a);
                Process.Start(psi);
            }
            else
            {
                Process.Start(new ProcessStartInfo(Paths.Executable, "--restarted") { UseShellExecute = false });
            }
        }
        catch (Exception ex)
        {
            Paths.Log($"Restart failed: {ex.Message}");
            return;
        }
        Quit();
    }
}
