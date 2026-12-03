using System;
using System.Globalization;
using System.Windows.Controls;
using System.Windows.Data;
using Nimbus.ViewModels;

namespace Nimbus.Views;

public partial class StatsView : UserControl
{
    public StatsView()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) => { if (IsVisible && DataContext is StatsViewModel vm) vm.Refresh(); };
    }
}

/// <summary>0-1 fraction -> bar width (max 420).</summary>
public sealed class FractionToWidth : IValueConverter
{
    public static readonly FractionToWidth Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is double d ? Math.Max(4, Math.Clamp(d, 0, 1) * 420) : 4d;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
