using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PewPewBoomBoom.App.ViewModels;

namespace PewPewBoomBoom.App;

/// <summary>Draws one channel and turns dragging into view model calls.</summary>
public partial class ChannelControl : UserControl
{
    private Point? _dragStart;

    public ChannelControl() => InitializeComponent();

    private ChannelViewModel? Channel => DataContext as ChannelViewModel;

    private static T Row<T>(object sender) => (T)((FrameworkElement)sender).DataContext;

    /// <summary>Lets the device list grow until the slider is at its smallest. A longer list scrolls.</summary>
    private void OnColumnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var rows = Rows.RowDefinitions;
        var frame = Column.Padding.Top + Column.Padding.Bottom + Column.BorderThickness.Top + Column.BorderThickness.Bottom;
        var others = rows[0].ActualHeight + rows[2].MinHeight + rows[3].ActualHeight + rows[4].ActualHeight;
        DeviceArea.MaxHeight = Math.Max(0, Column.ActualHeight - frame - others);
    }

    private void OnMenuClick(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        button.ContextMenu!.DataContext = button.DataContext;
        button.ContextMenu.PlacementTarget = button;
        button.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        button.ContextMenu.IsOpen = true;
    }

    private void OnFaderWheel(object sender, MouseWheelEventArgs e)
    {
        ((Slider)sender).Value += Math.Sign(e.Delta) * 2;
        e.Handled = true;
    }

    private void OnDragStart(object sender, MouseButtonEventArgs e) => _dragStart = e.GetPosition(this);

    private void OnDeviceDrag(object sender, MouseEventArgs e)
    {
        if (!Row<DeviceRow>(sender).IsHidden)
        {
            Drag(sender, Row<DeviceRow>(sender), e);
        }
    }

    private void OnAppDrag(object sender, MouseEventArgs e) => Drag(sender, Row<AppRow>(sender), e);

    private void Drag(object sender, object row, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            _dragStart = null;
        }
        else if (_dragStart is { } start && DragMath.IsDrag(e.GetPosition(this) - start))
        {
            _dragStart = null;
            var element = (FrameworkElement)sender;
            element.Opacity = 0.5;
            DragDrop.DoDragDrop(element, new DataObject(row.GetType(), row), DragDropEffects.Move);
            element.Opacity = 1;
        }
    }

    private void OnDeviceDragOver(object sender, DragEventArgs e)
    {
        // Devices are ordered inside one channel. Anything else is for the column to handle.
        if (e.Data.GetData(typeof(DeviceRow)) is DeviceRow dragged)
        {
            var target = Row<DeviceRow>(sender);
            var allowed = dragged.Channel == target.Channel && dragged != target && !target.IsHidden;
            e.Effects = allowed ? DragDropEffects.Move : DragDropEffects.None;
            ((FrameworkElement)sender).RenderTransform = allowed ? new TranslateTransform(0, IsBelow(sender, e) ? -3 : 3) : null;
            e.Handled = true;
        }
    }

    private void OnDeviceDrop(object sender, DragEventArgs e)
    {
        ((FrameworkElement)sender).RenderTransform = null;
        if (e.Data.GetData(typeof(DeviceRow)) is DeviceRow dragged)
        {
            var target = Row<DeviceRow>(sender);
            if (dragged.Channel == target.Channel && !target.IsHidden)
            {
                Channel?.MoveDevice(dragged.Id, target.Id, IsBelow(sender, e));
            }

            e.Handled = true;
        }
    }

    private static bool IsBelow(object sender, DragEventArgs e)
    {
        var element = (FrameworkElement)sender;
        return DragMath.IsBelow(e.GetPosition(element).Y, element.ActualHeight);
    }

    private void OnDeviceKey(object sender, KeyEventArgs e)
    {
        if (e.KeyboardDevice.Modifiers == ModifierKeys.Alt && e.SystemKey is Key.Up or Key.Down)
        {
            Channel?.MoveDevice(Row<DeviceRow>(sender), e.SystemKey == Key.Up ? -1 : 1);
            e.Handled = true;
        }
    }

    private void OnAppDragOver(object sender, DragEventArgs e)
    {
        var allowed = e.Data.GetDataPresent(typeof(AppRow)) && Channel?.AcceptsApps == true;
        e.Effects = allowed ? DragDropEffects.Move : DragDropEffects.None;
        Column.BorderBrush = allowed ? (Brush)FindResource("AccentBrush") : Brushes.Transparent;
        e.Handled = true;
    }

    private void OnDragLeave(object sender, DragEventArgs e)
    {
        Column.BorderBrush = Brushes.Transparent;
        if (sender != this)
        {
            ((FrameworkElement)sender).RenderTransform = null;
        }
    }

    private void OnAppDrop(object sender, DragEventArgs e)
    {
        Column.BorderBrush = Brushes.Transparent;
        if (e.Data.GetData(typeof(AppRow)) is AppRow app && Channel is { AcceptsApps: true } channel)
        {
            app.PinTo(channel.Id);
            e.Handled = true;
        }
    }
}
