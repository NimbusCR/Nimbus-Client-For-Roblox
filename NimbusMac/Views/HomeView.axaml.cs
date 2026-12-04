using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Nimbus.Games;
using Nimbus.Services;
using Nimbus.ViewModels;

namespace Nimbus.Views;

public partial class HomeView : UserControl
{
    /// <summary>Raised when the user clicks a game tile.</summary>
    public event Action<GameInfo>? GameSelected;

    /// <summary>PLAY in the side panel.</summary>
    public event Action<GameDetailsViewModel>? PlayRequested;

    /// <summary>The server-browser button in the side panel.</summary>
    public event Action<GameDetailsViewModel>? ServersRequested;

    public event Action? AddServerRequested;
    public event Action<FriendInfo>? JoinFriendRequested;
    public event Action<PrivateServer>? JoinServerRequested;
    public event Action<PrivateServer>? RemoveServerRequested;

    public event Action<LastServer>? RejoinRequested;
    public event Action<LastServer>? WaitForSpotRequested;
    public event Action<FriendInfo>? FollowFriendRequested;

    public HomeView() => InitializeComponent();

    private HomeViewModel? Vm => DataContext as HomeViewModel;

    private static T? ItemOf<T>(object? sender) where T : class => (sender as Control)?.DataContext as T;

    private void RejoinLastServer_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm?.LastServer is { } s) RejoinRequested?.Invoke(s);
    }

    private void WaitLastServer_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm?.LastServer is { } s) WaitForSpotRequested?.Invoke(s);
    }

    private void FollowFriend_Click(object? sender, RoutedEventArgs e)
    {
        if (ItemOf<FriendInfo>(sender) is { } f) FollowFriendRequested?.Invoke(f);
    }

    /// <summary>⌘K: jump to the search box.</summary>
    public void FocusSearch()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void AddServer_Click(object? sender, RoutedEventArgs e) => AddServerRequested?.Invoke();

    private void JoinFriend_Click(object? sender, RoutedEventArgs e)
    {
        if (ItemOf<FriendInfo>(sender) is { } friend) JoinFriendRequested?.Invoke(friend);
    }

    private void JoinServer_Click(object? sender, RoutedEventArgs e)
    {
        if (ItemOf<PrivateServer>(sender) is { } ps) JoinServerRequested?.Invoke(ps);
    }

    private void RemoveServer_Click(object? sender, RoutedEventArgs e)
    {
        if (ItemOf<PrivateServer>(sender) is { } ps) RemoveServerRequested?.Invoke(ps);
    }

    private void Tile_Tapped(object? sender, TappedEventArgs e)
    {
        if (ItemOf<GameInfo>(sender) is { } game) GameSelected?.Invoke(game);
    }

    private void Play_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm?.Selected is { } game) PlayRequested?.Invoke(game);
    }

    private void Servers_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm?.Selected is { } game) ServersRequested?.Invoke(game);
    }

    private async void Search_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm is { } vm) await vm.SearchAsync();
    }

    private async void SearchBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (Vm is not { } vm) return;
        if (e.Key == Key.Enter) await vm.SearchAsync();
        else if (e.Key == Key.Escape) vm.ClearSearch();
    }

    private void ClearSearch_Click(object? sender, RoutedEventArgs e) => Vm?.ClearSearch();

    private async void Refresh_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm) return;
        vm.ClearSearch();
        await vm.LoadAsync();
    }
}
