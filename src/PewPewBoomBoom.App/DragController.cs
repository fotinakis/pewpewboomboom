using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using PewPewBoomBoom.App.ViewModels;

namespace PewPewBoomBoom.App;

/// <summary>
/// Carries a copy of a device or app with the mouse, and opens a slot where it will land. Letting go glides the copy
/// into the slot.
/// </summary>
public sealed class DragController
{
    private readonly FrameworkElement _root;
    private readonly DispatcherTimer _scroll = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(15) };
    private IChannelDragTarget? _source;
    private IDrag? _drag;
    private HeldCopy? _copy;
    private Vector _grab;
    private Point _mouse;

    /// <param name="root">Holds the channels.</param>
    /// <param name="surface">Lies over the root and shows the copy.</param>
    public DragController(FrameworkElement root, Canvas surface)
    {
        _root = root;
        Surface = surface;
        _scroll.Tick += (_, _) => Scroll();
    }

    /// <summary>Positions are relative to this.</summary>
    public Canvas Surface { get; }

    /// <summary>False once the item is let go, even while it glides into place.</summary>
    public bool IsHolding => _source is not null;

    public bool IsHeldBy(IChannelDragTarget channel) => ReferenceEquals(_source, channel);

    /// <param name="item">A device or app row in the channel.</param>
    /// <param name="grab">The point in the row that was pressed.</param>
    public void Begin(IChannelDragTarget source, FrameworkElement item, Point grab)
    {
        if (source.Channel is not { } channel)
        {
            return;
        }

        Settle();
        _grab = (Vector)grab;
        _copy = new HeldCopy(item) { Position = item.TranslatePoint(default, Surface) };
        _mouse = _copy.Position + _grab;
        Surface.Children.Add(_copy);
        _source = source;
        if (item.DataContext is DeviceRow device)
        {
            _drag = new DeviceDrag(channel, device);
            _scroll.Start();
        }
        else
        {
            _drag = new AppDrag(channel, (AppRow)item.DataContext);
        }
    }

    public void MoveTo(Point mouse)
    {
        if (_source is not { } source || _copy is not { } copy)
        {
            return;
        }

        _mouse = mouse;
        copy.Position = mouse - _grab;
        switch (_drag)
        {
            case DeviceDrag device:
                MoveDevice(source, device, copy);
                break;
            case AppDrag app:
                MoveApp(app);
                break;
        }
    }

    public void Drop() => LetGo(drag => drag.Drop());

    public void Cancel() => LetGo(drag => drag.Cancel());

    /// <summary>Ends the glide.</summary>
    public void Settle()
    {
        if (IsHolding)
        {
            Cancel();
        }

        Surface.Children.Clear();
        _copy = null;
        _drag?.Settle();
        _drag = null;
    }

    private void MoveDevice(IChannelDragTarget source, DeviceDrag drag, HeldCopy copy)
    {
        var inside = IsOver(source.DeviceMenuElement);
        int? index = null;
        if (inside)
        {
            var list = source.DeviceListControl;
            var heights = list.Items.Cast<DeviceRow>().Where(r => r != drag.Slot).Select(r => Row(list, r)?.ActualHeight ?? 0);
            index = DragMath.Slot(Surface.TranslatePoint(copy.Position, list).Y, heights);
        }

        if (drag.WouldMove(index))
        {
            ListMotion.Slide([source.DeviceListControl], () => drag.Slot, () => drag.MoveTo(index));
        }
    }

    private void MoveApp(AppDrag drag)
    {
        var over = ChannelUnderMouse()?.Channel;
        if (drag.WouldMove(over))
        {
            ListMotion.Slide([.. Channels().Select(c => c.AppListControl)], () => drag.Slot, () => drag.MoveOver(over));
            SlotRow(drag)?.BringIntoView();
        }
    }

    private void LetGo(Action<IDrag> end)
    {
        if (_source is not { } source || _drag is not { } drag || _copy is not { } copy)
        {
            return;
        }

        _source = null;
        _scroll.Stop();
        ListMotion.Slide([source.DeviceListControl, .. Channels().Select(c => c.AppListControl)], () => drag.Slot, () => end(drag));
        source.ReleaseDragCapture();
        if (SlotRow(drag) is { } slot)
        {
            slot.BringIntoView();
            _root.UpdateLayout();
            copy.GlideTo(slot.TranslatePoint(default, Surface), () => Arrive(copy));
        }
        else
        {
            Settle();
        }
    }

    /// <summary>A new drag can begin before the last copy arrives. It has already settled the old one.</summary>
    private void Arrive(HeldCopy copy)
    {
        if (_copy == copy)
        {
            Settle();
        }
    }

    private void Scroll()
    {
        if (_source is { } source && _drag is DeviceDrag)
        {
            var scroller = source.DeviceScrollerControl;
            var step = IsOver(source.DeviceMenuElement) ? DragMath.ScrollStep(Surface.TranslatePoint(_mouse, scroller).Y, scroller.ActualHeight) : 0;
            var offset = Math.Clamp(scroller.VerticalOffset + step, 0, scroller.ScrollableHeight);
            if (offset != scroller.VerticalOffset)
            {
                scroller.ScrollToVerticalOffset(offset);
                scroller.UpdateLayout();
                MoveTo(_mouse);
            }
        }
    }

    private FrameworkElement? SlotRow(IDrag drag) =>
        Channels().SelectMany(c => new[] { c.DeviceListControl, c.AppListControl }).Select(list => Row(list, drag.Slot)).FirstOrDefault(row => row is not null);

    private static FrameworkElement? Row(ItemsControl list, object item) => list.ItemContainerGenerator.ContainerFromItem(item) as FrameworkElement;

    private IChannelDragTarget? ChannelUnderMouse() => Channels().FirstOrDefault(c => c.IsVisible && IsOver(c.ColumnElement));

    private bool IsOver(UIElement element) => new Rect(element.RenderSize).Contains(Surface.TranslatePoint(_mouse, element));

    private IEnumerable<IChannelDragTarget> Channels() => Descendants(_root).OfType<IChannelDragTarget>();

    /// <summary>Channels aren't inside each other, so there is no need to look further into one.</summary>
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            if (child is not IChannelDragTarget)
            {
                foreach (var nested in Descendants(child))
                {
                    yield return nested;
                }
            }
        }
    }
}
