using Avalonia.Controls;
using Avalonia.Interactivity;
using Nimbus.ViewModels;

namespace Nimbus.Views;

public partial class OverlayView : UserControl
{
    public OverlayView()
    {
        InitializeComponent();
        PropertyChanged += (_, e) =>
        {
            if (e.Property != IsVisibleProperty || DataContext is not OverlayViewModel vm) return;
            if (IsVisible) { vm.RefreshPermission(); return; }
            // Leaving the page always ends move mode so the overlay goes back to click-through.
            if (vm.Moving) vm.Moving = false;
        };
    }

    private void AllowInput_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is OverlayViewModel vm) vm.RequestInputMonitoring();
    }

    private void Move_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is OverlayViewModel vm) vm.Moving = !vm.Moving;
    }

    private void ResetPosition_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is OverlayViewModel vm) vm.ResetPosition();
    }
}
