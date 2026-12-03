using System.Windows;
using System.Windows.Controls;
using Nimbus.ViewModels;

namespace Nimbus.Views;

public partial class OverlayView : UserControl
{
    public OverlayView()
    {
        InitializeComponent();
        // Leaving the page always ends move mode so the overlay goes back to click-through.
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible || DataContext is not OverlayViewModel vm) return;
            if (vm.Moving) vm.Moving = false;
            if (vm.FpsMoving) vm.FpsMoving = false;
        };
    }

    private void MoveFps_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is OverlayViewModel vm) vm.FpsMoving = !vm.FpsMoving;
    }

    private void ResetFpsPosition_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is OverlayViewModel vm) vm.ResetFpsPosition();
    }

    private void RestartAdmin_Click(object sender, RoutedEventArgs e) => App.RestartAsAdmin();

    private void Move_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is OverlayViewModel vm) vm.Moving = !vm.Moving;
    }

    private void ResetPosition_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is OverlayViewModel vm) vm.ResetPosition();
    }
}
