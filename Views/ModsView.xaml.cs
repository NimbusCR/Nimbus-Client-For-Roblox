using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using Microsoft.Win32;
using Nimbus.Services;
using Nimbus.ViewModels;

namespace Nimbus.Views;

public partial class ModsView : UserControl
{
    public ModsView() => InitializeComponent();

    private void Choose_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ModSlotViewModel slot }) return;

        var dialog = new OpenFileDialog { Filter = slot.Slot.FileFilter, Title = $"Choose a {slot.Name.ToLowerInvariant()}" };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;

        try
        {
            slot.Choose(dialog.FileName);
        }
        catch (Exception ex)
        {
            Paths.Log($"Mod copy failed: {ex}");
            MessageBox.Show($"Couldn't use that file: {ex.Message}", "Nimbus", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ModSlotViewModel slot }) slot.Reset();
    }
}

/// <summary>
/// Loads an image file fully into memory so the file isn't locked (it gets overwritten when
/// the user picks a new one) and a changed file isn't served from WPF's image cache.
/// </summary>
public sealed class FileImageConverter : IValueConverter
{
    public static readonly FileImageConverter Instance = new();

    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not string path || !File.Exists(path)) return null;
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
