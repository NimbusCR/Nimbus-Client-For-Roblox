using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Nimbus.Services;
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

    // ---------------- Themes ----------------

    private ThemesViewModel? Themes => ThemesSection.DataContext as ThemesViewModel;

    private void ThemeCard_Click(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is ThemeCard card) Themes?.Select(card.Name);
    }

    private async void ChooseBackground_Click(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } top || Themes is not { } themes) return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a background picture",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Pictures") { Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.bmp", "*.gif", "*.webp" } },
            },
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;

        try
        {
            themes.ChooseBackground(path);
        }
        catch (Exception ex)
        {
            Paths.Log($"Couldn't set background picture: {ex.Message}");
            await PromptWindow.Tell(top as Window, "Nimbus", $"Nimbus couldn't use that picture: {ex.Message}");
        }
    }

    private void RemoveBackground_Click(object? sender, RoutedEventArgs e) => Themes?.RemoveBackground();
}
