using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using PewPewBoomBoom.App.ViewModels;
using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.App;

public partial class EqPanel : UserControl
{
    public EqPanel()
    {
        InitializeComponent();
        Curve.BandChanged += (index, band) => ViewModel?.UpdateBand(index, band);
    }

    private EqPanelViewModel? ViewModel => DataContext as EqPanelViewModel;

    private void OnBackdropClick(object sender, MouseButtonEventArgs e)
    {
        if (ViewModel is { IsConfirmingElevation: false })
        {
            ViewModel.IsOpen = false;
        }
    }

    private void OnPresetClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string presetId })
        {
            ViewModel?.SelectPreset(presetId);
        }
    }

    private void OnTiltDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 && sender is FrameworkElement { Tag: string which })
        {
            ViewModel?.ResetTilt(which);
            e.Handled = true;
        }
    }
}

public sealed class EqPresetMatchConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values.Length == 2
        && values[0] is string activeId
        && values[1] is string buttonId
        && string.Equals(activeId, buttonId, StringComparison.OrdinalIgnoreCase);

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class InvertBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is bool b && !b;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is bool b && !b;
}
