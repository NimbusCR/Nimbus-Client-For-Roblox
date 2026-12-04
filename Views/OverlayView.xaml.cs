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

    // ---------------- Themes ----------------

    private ThemesViewModel? Themes => ThemesSection.DataContext as ThemesViewModel;

    private void ThemeCard_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ThemeCard card }) Themes?.Select(card.Name);
    }

    private void RestartTheme_Click(object sender, RoutedEventArgs e) => App.Restart();

    private void ChooseBackground_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choose a background picture",
            Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp|All files|*.*",
        };
        if (dialog.ShowDialog() == true) Themes?.ChooseBackground(dialog.FileName);
    }

    private void RemoveBackground_Click(object sender, RoutedEventArgs e) => Themes?.RemoveBackground();
}
