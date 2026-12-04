using Avalonia.Controls;
using Nimbus.ViewModels;

namespace Nimbus.Views;

public partial class StatsView : UserControl
{
    public StatsView()
    {
        InitializeComponent();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && IsVisible && DataContext is StatsViewModel vm) vm.Refresh();
        };
    }
}
