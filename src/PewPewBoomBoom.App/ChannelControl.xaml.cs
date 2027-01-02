using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PewPewBoomBoom.App.ViewModels;

namespace PewPewBoomBoom.App;

/// <summary>Draws one channel and passes presses on its rows to the <see cref="DragController"/>.</summary>
public partial class ChannelControl : UserControl, IChannelDragTarget
{
    private (FrameworkElement Item, Point At, Action? Click)? _press;

    public ChannelControl()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible && DeviceButton.IsChecked == true)
            {
                DeviceButton.IsChecked = false;
            }
        };
    }

    public ChannelViewModel? Channel => DataContext as ChannelViewModel;

    public UIElement ColumnElement => this;

    public UIElement DeviceMenuElement => DeviceMenu;

    public ItemsControl DeviceListControl => DeviceList;

    public ItemsControl AppListControl => AppList;

    public ScrollViewer DeviceScrollerControl => DeviceScroller;

    public void ReleaseDragCapture() => ReleaseMouseCapture();

    private DragController? Drags => (Window.GetWindow(this) as MainWindow)?.Drags;

    private static T Row<T>(object sender) => (T)((FrameworkElement)sender).DataContext;

    /// <summary>The open list closes like a menu: with Escape, a click elsewhere, or by leaving the window.</summary>
    private void OnMenuOpened(object sender, RoutedEventArgs e)
    {
        PlaceMenu();
        if (Window.GetWindow(this) is { } window)
        {
            window.PreviewMouseDown += OnWindowMouseDown;
            window.PreviewKeyDown += OnWindowKeyDown;
            window.Deactivated += OnWindowDeactivated;
        }
    }

    private void OnMenuClosed(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is { } window)
        {
            window.PreviewMouseDown -= OnWindowMouseDown;
            window.PreviewKeyDown -= OnWindowKeyDown;
            window.Deactivated -= OnWindowDeactivated;
        }
    }

    private void OnWindowMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is Visual source && !DeviceMenu.IsAncestorOf(source) && !DeviceButton.IsAncestorOf(source))
        {
            DeviceButton.IsChecked = false;
        }
    }

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DeviceButton.IsChecked = false;
            DeviceButton.Focus();
            e.Handled = true;
        }
    }

    private void OnWindowDeactivated(object? sender, EventArgs e) => DeviceButton.IsChecked = false;

    private void OnMenuLayerSizeChanged(object sender, SizeChangedEventArgs e) => PlaceMenu();

    /// <summary>Lines the list up with its button, or with the window's edge when it doesn't fit.</summary>
    private void PlaceMenu()
    {
        if (Window.GetWindow(this)?.Content is FrameworkElement root)
        {
            var room = root.ActualWidth - MenuLayer.TranslatePoint(default, root).X;
            Canvas.SetLeft(DeviceMenu, Math.Min(0, room - DeviceMenu.Width));
        }
    }

    private void OnFaderWheel(object sender, MouseWheelEventArgs e)
    {
        ((Slider)sender).Value += Math.Sign(e.Delta) * 2;
        e.Handled = true;
    }

    /// <summary>A press can begin a drag, so the button is clicked only when the mouse lets go.</summary>
    private void OnDevicePress(object sender, MouseButtonEventArgs e)
    {
        var button = (Button)sender;
        Press(button.Tag, e, () => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
        e.Handled = true;
    }

    private void OnDeviceClick(object sender, RoutedEventArgs e) => Channel?.UseDevice(Row<DeviceRow>(sender));

    private void OnAppPress(object sender, MouseButtonEventArgs e) => Press(sender, e);

    // Capturing from the press on means a fast flick can't leave the row before the drag begins.
    private void Press(object sender, MouseButtonEventArgs e, Action? click = null)
    {
        var item = (FrameworkElement)sender;
        _press = (item, e.GetPosition(item), click);
        if (CaptureMouse())
        {
            Cursor = HandCursors.Closed;
        }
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
        _press?.Click?.Invoke();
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
