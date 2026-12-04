using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Nimbus.Services;
using Nimbus.ViewModels;

namespace Nimbus.Views;

public partial class ModsView : UserControl
{
    public ModsView() => InitializeComponent();

    private async void Choose_Click(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not ModSlotViewModel slot) return;
        if (TopLevel.GetTopLevel(this) is not { } top) return;

        var type = slot.Slot.FileType;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = $"Choose a {slot.Name.ToLowerInvariant()}",
            AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType(type.ToUpperInvariant()) { Patterns = new[] { "*." + type } } },
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;

        try
        {
            slot.Choose(path);
        }
        catch (Exception ex)
        {
            Paths.Log($"Mod copy failed: {ex}");
            await PromptWindow.Tell(top as Window, "Nimbus", $"Couldn't use that file: {ex.Message}");
        }
    }

    private void Reset_Click(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is ModSlotViewModel slot) slot.Reset();
    }
}
