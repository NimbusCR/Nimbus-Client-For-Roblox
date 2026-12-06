using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Nimbus.Games;
using Nimbus.ViewModels;

namespace Nimbus.Views;

public partial class GameDetailsView : UserControl
{
    /// <summary>Raised with the launch link when the user presses Play or Join.</summary>
    public event Action<GameDetailsViewModel, string>? LaunchRequested;
    public event Action? CloseRequested;

    public GameDetailsView() => InitializeComponent();

    private GameDetailsViewModel? Vm => DataContext as GameDetailsViewModel;

    private void Backdrop_Click(object sender, MouseButtonEventArgs e) => CloseRequested?.Invoke();

    // Stops clicks inside the panel from reaching the backdrop.
    private void Panel_Click(object sender, MouseButtonEventArgs e) => e.Handled = true;

    private void Close_Click(object sender, RoutedEventArgs e) => CloseRequested?.Invoke();

    private async void Play_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm) return;
        if (sender is Button b) b.IsEnabled = false;
        try
        {
            var link = await vm.GetPlayLinkAsync();
            LaunchRequested?.Invoke(vm, link);
        }
        finally
        {
            if (sender is Button b2) b2.IsEnabled = true;
        }
    }

    private void JoinServer_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is { } vm && sender is FrameworkElement { DataContext: ServerInfo server })
            LaunchRequested?.Invoke(vm, Format.LaunchLink(vm.Game.PlaceId, server.Id));
    }

    /// <summary>Join an exact server from a pasted server ID (JobId) or server link.</summary>
    private async void JoinById_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm) return;
        var owner = Window.GetWindow(this);
        var result = PromptWindow.Ask(owner, "Join by server ID",
            $"Paste a server ID (also called a JobId), a short one like 9460-4c12, or a server link, and Nimbus joins that exact server of {vm.Game.Name}.",
            "Server ID or link", okText: "Join",
            validate: (text, _) => ServerIds.Parse(text) is null && ServerIds.ParseShort(text) is null ? ServerIds.HowToFind : null);
        if (result is not { } r) return;

        // Full ID or link: join straight away. A pasted link knows its own place, so it wins.
        if (ServerIds.Parse(r.First) is { } target)
        {
            LaunchRequested?.Invoke(vm, Format.LaunchLink(target.PlaceId ?? vm.Game.PlaceId, target.JobId));
            return;
        }

        // Short ID: find the full one in the game's public server list.
        if (ServerIds.ParseShort(r.First) is not { } shortId) return;
        if (sender is Button b) b.IsEnabled = false;
        try
        {
            if (await vm.FindServerAsync(shortId) is not { } server)
            {
                MessageBox.Show(owner!,
                    $"Nimbus couldn't find a server with ID {shortId} in {vm.Game.Name}.\n\n" +
                    "It may have shut down, be a private server, or be one of too many servers to search. " +
                    "If you can, paste the full server ID instead.",
                    "Server not found", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (server.IsFull) WaitRequested?.Invoke(vm, server); // joins as soon as someone leaves
            else LaunchRequested?.Invoke(vm, Format.LaunchLink(vm.Game.PlaceId, server.Id));
        }
        finally
        {
            if (sender is Button b2) b2.IsEnabled = true;
        }
    }

    /// <summary>"Wait for a spot" on a full server.</summary>
    public event Action<GameDetailsViewModel, ServerInfo>? WaitRequested;

    private void WaitServer_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is { } vm && sender is FrameworkElement { DataContext: ServerInfo server })
            WaitRequested?.Invoke(vm, server);
    }

    private async void RefreshServers_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is { } vm) await vm.LoadServersAsync();
    }
}

/// <summary>Turns a 0-1 server fill ratio into the width of the little player bar.</summary>
public sealed class FillToWidth : IValueConverter
{
    public static readonly FillToWidth Instance = new();
    private const double MaxWidth = 110;

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is double d ? Math.Clamp(d, 0, 1) * MaxWidth : 0d;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
