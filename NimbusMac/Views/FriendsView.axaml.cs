using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Nimbus.Games;
using Nimbus.Services;
using Nimbus.ViewModels;

namespace Nimbus.Views;

public partial class FriendsView : UserControl
{
    /// <summary>Raised with a roblox:// link when the user clicks Join on a friend.</summary>
    public event Action<string>? JoinRequested;
    public event Action<FriendInfo>? FollowRequested;
    public event Action<FriendInfo>? FavoriteRequested;

    public FriendsView()
    {
        InitializeComponent();

        // Load the first time the tab is opened; refresh statuses whenever it's shown again.
        PropertyChanged += async (_, e) =>
        {
            if (e.Property != IsVisibleProperty || !IsVisible || Vm is not { } vm) return;
            if (!vm.HasLoaded) await vm.LoadAsync();
            else await vm.RefreshPresenceAsync();
        };
    }

    private FriendsViewModel? Vm => DataContext as FriendsViewModel;

    private static FriendInfo? FriendOf(object? sender) => (sender as Control)?.DataContext as FriendInfo;

    private async void SignIn_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm is { } vm) await vm.SignInAsync();
    }

    private async void Username_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Vm is { } vm) await vm.SignInAsync();
    }

    private void SignOut_Click(object? sender, RoutedEventArgs e) => Vm?.SignOut();

    private async void Refresh_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm is { } vm) await vm.LoadAsync();
    }

    private void EditAvatar_Click(object? sender, RoutedEventArgs e) => Paths.Open(RobloxUsers.AvatarEditorUrl);

    private void MyProfile_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm?.UserId is { } id) Paths.Open(RobloxUsers.ProfileUrl(id));
    }

    private void FriendProfile_Click(object? sender, RoutedEventArgs e)
    {
        if (FriendOf(sender) is { } f) Paths.Open(RobloxUsers.ProfileUrl(f.Id));
    }

    private async void AddFriend_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm) return;
        var owner = TopLevel.GetTopLevel(this) as Window;
        var result = await PromptWindow.Ask(owner, "Add friends",
            "Type Roblox usernames (not display names). Add lots at once by separating them with commas, like: Builderman, Alex123, Sam_RBX. You'll see when they're online, get an alert when they start playing, and can join them.",
            "Usernames", okText: "Add",
            validate: (names, _) => names.Trim().Length < 3 ? "Type at least one username." : null);
        if (result is not { } r) return;

        var error = await vm.AddFriendsAsync(r.First);
        if (error is not null) await PromptWindow.Tell(owner, "Nimbus", error);
    }

    private void RemoveFriend_Click(object? sender, RoutedEventArgs e)
    {
        if (FriendOf(sender) is { } f) Vm?.RemoveTracked(f);
    }

    private void Follow_Click(object? sender, RoutedEventArgs e)
    {
        if (FriendOf(sender) is { } f) FollowRequested?.Invoke(f);
    }

    private void Favorite_Click(object? sender, RoutedEventArgs e)
    {
        if (FriendOf(sender) is { } f) FavoriteRequested?.Invoke(f);
    }

    private void Join_Click(object? sender, RoutedEventArgs e)
    {
        if (FriendOf(sender) is { } f) JoinRequested?.Invoke(RobloxUsers.JoinLink(f.Id));
    }
}
