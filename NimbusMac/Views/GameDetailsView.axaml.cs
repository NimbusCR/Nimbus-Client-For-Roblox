using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Nimbus.Games;
using Nimbus.ViewModels;

namespace Nimbus.Views;

public partial class GameDetailsView : UserControl
{
    /// <summary>Raised with the launch link when the user presses Play or Join.</summary>
    public event Action<GameDetailsViewModel, string>? LaunchRequested;
    public event Action? CloseRequested;

    /// <summary>"Wait for a spot" on a full server.</summary>
    public event Action<GameDetailsViewModel, ServerInfo>? WaitRequested;

    public GameDetailsView() => InitializeComponent();

    private GameDetailsViewModel? Vm => DataContext as GameDetailsViewModel;

    private void Backdrop_PointerPressed(object? sender, PointerPressedEventArgs e) => CloseRequested?.Invoke();

    // Stops clicks inside the panel from reaching the backdrop.
    private void Panel_PointerPressed(object? sender, PointerPressedEventArgs e) => e.Handled = true;

    private void Close_Click(object? sender, RoutedEventArgs e) => CloseRequested?.Invoke();

    private async void Play_Click(object? sender, RoutedEventArgs e)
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

    private void JoinServer_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm is { } vm && (sender as Control)?.DataContext is ServerInfo server)
            LaunchRequested?.Invoke(vm, Format.LaunchLink(vm.Game.PlaceId, server.Id));
    }

    private void WaitServer_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm is { } vm && (sender as Control)?.DataContext is ServerInfo server)
            WaitRequested?.Invoke(vm, server);
    }

    /// <summary>Join an exact server from a pasted server ID (JobId) or server link.</summary>
    private async void JoinById_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm) return;
        var owner = TopLevel.GetTopLevel(this) as Window;
        var result = await PromptWindow.Ask(owner, "Join by server ID",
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
                await PromptWindow.Tell(owner, "Server not found",
                    $"Nimbus couldn't find a server with ID {shortId} in {vm.Game.Name}.\n\n" +
                    "It may have shut down, be a private server, or be one of too many servers to search. " +
                    "If you can, paste the full server ID instead.");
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

    private async void RefreshServers_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm is { } vm) await vm.LoadServersAsync();
    }
}
