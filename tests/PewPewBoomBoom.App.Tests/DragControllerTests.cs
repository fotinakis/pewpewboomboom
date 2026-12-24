using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PewPewBoomBoom.App.ViewModels;
using PewPewBoomBoom.Core;
using static PewPewBoomBoom.App.Tests.MainWindowTests;

namespace PewPewBoomBoom.App.Tests;

/// <summary>Drags across the real window, without a mouse.</summary>
public class DragControllerTests
{
    private static readonly Point Grab = new(12, 10);

    private static ChannelControl Column(MainWindow window, ChannelViewModel channel) => Find<ChannelControl>(window).First(c => c.DataContext == channel);

    /// <summary>The row as the template draws it.</summary>
    private static Grid Row(DependencyObject root, object row) => Find<Grid>(root).First(g => g.DataContext == row && g.Name is ("Device" or "Chip"));

    private static Point At(MainWindow window, FrameworkElement element, double x, double y) => element.TranslatePoint(new Point(x, y), window.Drags.Surface);

    private static HeldCopy Copy(MainWindow window) => Assert.IsType<HeldCopy>(Assert.Single(window.Drags.Surface.Children));

    private static string Order(ChannelViewModel channel) => string.Join(',', channel.Devices.Select(d => d.Name[..2]));

    [Fact]
    public void A_copy_of_the_device_follows_the_mouse_and_the_list_makes_room() => WithWindow((window, rig) =>
    {
        var column = Column(window, rig.Main.Game);
        var item = Row(column, rig.Main.Game.Devices[0]);
        var start = At(window, item, 0, 0);
        window.Drags.Begin(column, item, Grab);
        Assert.Equal(start, Copy(window).Position);
        Assert.Equal(item.RenderSize, new Size(Copy(window).Width, Copy(window).Height));
        Assert.True(rig.Main.Game.Devices[0].IsHeld);

        var step = new Vector(4, 60);
        window.Drags.MoveTo(start + (Vector)Grab + step);
        Sta.Settle();
        Save(window, "drag-device");
        Assert.Equal(start + step, Copy(window).Position);
        Assert.Equal("Sp,Wi,TV,US", Order(rig.Main.Game));
        Assert.Equal(0, rig.Edits);

        window.Drags.Drop();
        Assert.False(window.Drags.IsHolding);
        window.Drags.Settle();
        Assert.Empty(window.Drags.Surface.Children);
        Assert.Equal("Sp,Wi,TV,US", Order(rig.Main.Game));
        Assert.All(rig.Main.Game.Devices, d => Assert.False(d.IsHeld));
        Assert.Equal(1, rig.Edits);
    });

    [Fact]
    public void Leaving_the_channel_sends_a_device_back() => WithWindow((window, rig) =>
    {
        var column = Column(window, rig.Main.Game);
        window.Drags.Begin(column, Row(column, rig.Main.Game.Devices[0]), Grab);
        window.Drags.MoveTo(At(window, column, 50, 400));
        Assert.Equal("Sp,TV,US,Wi", Order(rig.Main.Game));

        window.Drags.MoveTo(At(window, Column(window, rig.Main.Chat), 50, 400));
        Assert.Equal("Wi,Sp,TV,US", Order(rig.Main.Game));

        window.Drags.Drop();
        window.Drags.Settle();
        Assert.Equal(0, rig.Edits);
    });

    [Fact]
    public void An_app_gets_a_slot_in_the_channel_it_is_over() => WithWindow((window, rig) =>
    {
        var column = Column(window, rig.Main.Master);
        var spotify = rig.Main.Master.Apps[1];
        window.Drags.Begin(column, Row(column, spotify), Grab);
        window.Drags.MoveTo(At(window, Column(window, rig.Main.Game), 60, 300));
        Sta.Settle();
        Save(window, "drag-app");
        Assert.Equal(["DOOM", "Spotify", "Steam"], rig.Main.Game.Apps.Select(a => a.Name));
        Assert.True(rig.Main.Game.Apps[1].IsLanding);

        window.Drags.MoveTo(At(window, Column(window, rig.Main.Mic), 60, 300));
        Assert.Equal(["Steam", "DOOM"], rig.Main.Game.Apps.Select(a => a.Name));

        window.Drags.MoveTo(At(window, Column(window, rig.Main.Chat), 60, 300));
        window.Drags.Drop();
        window.Drags.Settle();
        Assert.Equal(ChannelId.Chat, rig.Settings.ChannelFor("spotify.exe"));
        Assert.DoesNotContain(rig.Main.Master.Apps, a => a.Name == "Spotify");
        Assert.All(rig.Main.Chat.Apps, a => Assert.False(a.IsHeld));
    });

    [Fact]
    public void A_new_drag_or_a_cancel_leaves_nothing_behind() => WithWindow((window, rig) =>
    {
        var column = Column(window, rig.Main.Master);
        window.Drags.Begin(column, Row(column, rig.Main.Master.Apps[0]), Grab);
        window.Drags.MoveTo(At(window, Column(window, rig.Main.Game), 60, 300));
        window.Drags.Cancel();
        window.Drags.Begin(column, Row(column, rig.Main.Master.Devices[0]), Grab);
        Assert.False(rig.Main.Master.Apps[0].IsHeld);
        Copy(window);

        window.Drags.Settle();
        Assert.False(window.Drags.IsHolding);
        Assert.False(rig.Main.Master.Devices[0].IsHeld);
        Assert.Equal(0, rig.Edits);
    });

    [Fact]
    public void Other_rows_slide_and_the_slot_moves_at_once() => WithWindow((window, rig) =>
    {
        var list = Find<ItemsControl>(Column(window, rig.Main.Game)).First(l => l.Name == "DeviceList");
        var (first, second) = (rig.Main.Game.Devices[0], rig.Main.Game.Devices[1]);
        ListMotion.Slide([list], () => first, () => rig.Main.Game.PreviewMove(first.Id, (second.Id, true)));

        Transform Motion(object row) => ((FrameworkElement)list.ItemContainerGenerator.ContainerFromItem(row)).RenderTransform;
        Assert.Equal(Transform.Identity, Motion(first));
        Assert.Equal(ListMotion.IsEnabled, Motion(second) is TranslateTransform);
    });

    [Fact]
    public void A_copy_without_motion_arrives_at_once() => WithWindow((window, rig) =>
    {
        var copy = new HeldCopy(Row(window, rig.Main.Game.Devices[0])) { Position = new Point(5, 6) };
        var arrived = false;
        copy.GlideTo(new Point(5, 6), () => arrived = true);

        Assert.True(arrived);
        Assert.Equal(new Point(5, 6), copy.Position);
    });
}
