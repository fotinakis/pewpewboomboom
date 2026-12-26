using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PewPewBoomBoom.App.ViewModels;

namespace PewPewBoomBoom.App;

/// <summary>Draws one channel and passes presses on its rows to the <see cref="DragController"/>.</summary>
public partial class ChannelControl : UserControl
{
    private (FrameworkElement Item, Point At)? _press;

    public ChannelControl() => InitializeComponent();

    private ChannelViewModel? Channel => DataContext as ChannelViewModel;

    private DragController? Drags => (Window.GetWindow(this) as MainWindow)?.Drags;

    private static T Row<T>(object sender) => (T)((FrameworkElement)sender).DataContext;

    /// <summary>Lets the device lists grow until the slider is at its smallest. Longer lists scroll.</summary>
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

    /// <summary>Scrolls the list under the mouse, or the other one when that one can't go further.</summary>
    private void OnDevicesWheel(object sender, MouseWheelEventArgs e)
    {
        var overHidden = e.OriginalSource is Visual source && HiddenDeviceScroller.IsAncestorOf(source);
        var (under, other) = overHidden ? (HiddenDeviceScroller, DeviceScroller) : (DeviceScroller, HiddenDeviceScroller);
        if (!CanScroll(under, e.Delta) && CanScroll(other, e.Delta))
        {
            other.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
            e.Handled = true;
        }
    }

    private static bool CanScroll(ScrollViewer list, int delta) =>
        list.IsVisible && (delta > 0 ? list.VerticalOffset > 0 : list.VerticalOffset < list.ScrollableHeight);

    private void OnFaderWheel(object sender, MouseWheelEventArgs e)
    {
        ((Slider)sender).Value += Math.Sign(e.Delta) * 2;
        e.Handled = true;
    }

    private void OnDevicePress(object sender, MouseButtonEventArgs e)
    {
        if (!Row<DeviceRow>(sender).IsHidden)
        {
            Press(sender, e);
        }
    }

    private void OnAppPress(object sender, MouseButtonEventArgs e) => Press(sender, e);

    // Capturing from the press on means a fast flick can't leave the row before the drag begins.
    private void Press(object sender, MouseButtonEventArgs e)
    {
        var item = (FrameworkElement)sender;
        _press = (item, e.GetPosition(item));
        Cursor = HandCursors.Closed;
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Drags is not { } drags)
        {
            return;
        }

        if (_press is { } press && DragMath.IsDrag(e.GetPosition(press.Item) - press.At))
        {
            _press = null;
            drags.Begin(this, press.Item, press.At);
        }

        if (drags.IsHeldBy(this))
        {
            drags.MoveTo(e.GetPosition(drags.Surface));
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        _press = null;
        if (Drags is { } drags && drags.IsHeldBy(this))
        {
            drags.Drop();
        }

        ReleaseMouseCapture();
    }

    // Also how Alt+Tab, or a window opening in front, ends a drag.
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (e.OriginalSource == this)
        {
            _press = null;
            ClearValue(CursorProperty);
            if (Drags is { } drags && drags.IsHeldBy(this))
            {
                drags.Cancel();
            }
        }
    }

    private void OnDeviceKey(object sender, KeyEventArgs e)
    {
        if (e.KeyboardDevice.Modifiers == ModifierKeys.Alt && e.SystemKey is Key.Up or Key.Down)
        {
            Channel?.MoveDevice(Row<DeviceRow>(sender), e.SystemKey == Key.Up ? -1 : 1);
            e.Handled = true;
        }
    }
}
