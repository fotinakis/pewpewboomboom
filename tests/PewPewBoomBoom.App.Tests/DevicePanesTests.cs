using System.Windows;
using System.Windows.Controls;

namespace PewPewBoomBoom.App.Tests;

public class DevicePanesTests
{
    private const double Button = 30;

    [Theory]
    [InlineData(200, 100, 200, 100)] // Everything fits.
    [InlineData(200, 1000, 200, 170)] // The hidden devices scroll in what is left.
    [InlineData(1000, 1000, 370 - DevicePanes.SmallestHiddenPane, DevicePanes.SmallestHiddenPane)]
    [InlineData(1000, 20, 350, 20)]
    [InlineData(1000, 0, 370, 0)]
    public void Hidden_devices_give_way_first(double devices, double hidden, double devicesShown, double hiddenShown) => Sta.Run(() =>
    {
        var panes = new DevicePanes { Children = { Scroller(devices), Scroller(hidden), new Border { Height = Button } } };
        panes.Measure(new Size(100, 400));
        panes.Arrange(new Rect(panes.DesiredSize));

        Assert.Equal([devicesShown, hiddenShown, Button], panes.Children.Cast<FrameworkElement>().Select(c => c.ActualHeight));
        Assert.Equal([0, devicesShown, devicesShown + hiddenShown], panes.Children.Cast<UIElement>().Select(c => c.TranslatePoint(default, panes).Y));
        Assert.Equal(devicesShown + hiddenShown + Button, panes.DesiredSize.Height);
    });

    private static ScrollViewer Scroller(double height) =>
        new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new Border { Height = height } };
}
