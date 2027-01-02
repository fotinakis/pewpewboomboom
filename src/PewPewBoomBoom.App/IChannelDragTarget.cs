using System.Windows;
using System.Windows.Controls;
using PewPewBoomBoom.App.ViewModels;

namespace PewPewBoomBoom.App;

/// <summary>The controls of a channel column that <see cref="DragController"/> interacts with.</summary>
public interface IChannelDragTarget
{
    ChannelViewModel? Channel { get; }

    bool IsVisible { get; }

    UIElement ColumnElement { get; }

    UIElement DeviceMenuElement { get; }

    ItemsControl DeviceListControl { get; }

    ItemsControl AppListControl { get; }

    ScrollViewer DeviceScrollerControl { get; }

    void ReleaseDragCapture();
}
