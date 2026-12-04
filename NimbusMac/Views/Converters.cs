using System;
using System.Globalization;
using System.IO;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;

namespace Nimbus.Views;

/// <summary>True when the bound value equals the parameter (e.g. Presence == "InGame"). Used for styling.</summary>
public sealed class IsEqual : IValueConverter
{
    public static readonly IsEqual Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        string.Equals(value?.ToString(), parameter?.ToString(), StringComparison.Ordinal);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Turns a 0-1 fraction into a bar width. The parameter is the full width (default 420).</summary>
public sealed class FractionToWidth : IValueConverter
{
    public static readonly FractionToWidth Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        double max = parameter is string s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var m) ? m : 420;
        double min = max >= 200 ? 4 : 0;
        return value is double d ? Math.Max(min, Math.Clamp(d, 0, 1) * max) : min;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>
/// Loads an image file fully into memory so the file isn't locked (it gets overwritten when the
/// user picks a new one) and a changed file always shows its new picture.
/// </summary>
public sealed class FileImageConverter : IValueConverter
{
    public static readonly FileImageConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string path || !File.Exists(path)) return null;
        try
        {
            using var stream = new MemoryStream(File.ReadAllBytes(path));
            return new Bitmap(stream);
        }
        catch
        {
            return null;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>An icon name ("Play", "Lock"...) -> its shape from Assets/Icons.axaml ("Icon.Play").</summary>
public sealed class IconConverter : IValueConverter
{
    public static readonly IconConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string name && Avalonia.Application.Current is { } app
        && app.TryGetResource("Icon." + name, null, out var geometry) ? geometry : null;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
