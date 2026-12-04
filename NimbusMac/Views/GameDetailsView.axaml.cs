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

    private async void RefreshServers_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm is { } vm) await vm.LoadServersAsync();
    }
}
