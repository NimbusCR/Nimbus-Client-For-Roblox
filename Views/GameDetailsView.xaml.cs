using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Nimbus.Games;
using Nimbus.Services;
using Nimbus.ViewModels;

namespace Nimbus.Views;

public partial class GameDetailsView : UserControl
{
    /// <summary>Raised with the launch link when the user presses Play or Join.</summary>
    public event Action<GameDetailsViewModel, string>? LaunchRequested;
    public event Action? CloseRequested;

    public GameDetailsView()
    {
        InitializeComponent();
        ServerSearch.Changed += UpdateSearchBanner;
        UpdateSearchBanner();
    }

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
    private void JoinById_Click(object sender, RoutedEventArgs e)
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

        // Short ID: already in the list? Join it. Otherwise search the rest of the game's servers
        // in the background (Roblox only allows ~300 a minute) and join when it's found.
        if (ServerIds.ParseShort(r.First) is not { } shortId) return;
        if (vm.FindLoadedServer(shortId) is { } loaded)
        {
            JoinFound(vm, loaded);
            return;
        }
        ServerSearch.Start(vm.Game.PlaceId, vm.Game.Name, vm.Game.PlayerCount, shortId, server => JoinFound(vm, server));
    }

    private void JoinFound(GameDetailsViewModel vm, ServerInfo server)
    {
        if (server.IsFull) WaitRequested?.Invoke(vm, server); // joins as soon as someone leaves
        else LaunchRequested?.Invoke(vm, Format.LaunchLink(vm.Game.PlaceId, server.Id));
    }

    private void CancelSearch_Click(object sender, RoutedEventArgs e) => ServerSearch.Cancel();

    /// <summary>Shows the patient search's progress (it keeps running if this panel is closed).</summary>
    private void UpdateSearchBanner()
    {
        SearchBanner.Visibility = ServerSearch.IsSearching ? Visibility.Visible : Visibility.Collapsed;
        if (!ServerSearch.IsSearching) return;
        SearchTitle.Text = $"Looking for server {ServerSearch.ShortId} in {ServerSearch.GameName}";
        SearchProgress.Text = ServerSearch.ProgressText;
        SearchBar.IsIndeterminate = ServerSearch.EstimatedTotal is null || ServerSearch.Searched >= ServerSearch.EstimatedTotal;
        if (!SearchBar.IsIndeterminate) SearchBar.Value = ServerSearch.Searched / (double)ServerSearch.EstimatedTotal!.Value;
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
