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
