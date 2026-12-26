using PewPewBoomBoom.App.ViewModels;
using PewPewBoomBoom.Core;
using static PewPewBoomBoom.App.Tests.Rig;

namespace PewPewBoomBoom.App.Tests;

public class DeviceDragTests
{
    private readonly Rig _rig = new(Channel(ChannelId.Game, [Device("a"), Device("h", enabled: false), Device("b"), Device("c")]));

    private ChannelViewModel Game => _rig.Main.Game;

    private string Shown => string.Concat(Game.Devices.Select(d => d.Id));

    [Theory]
    [InlineData(0, 0, "abc")]
    [InlineData(0, 1, "bac")]
    [InlineData(0, 2, "bca")]
    [InlineData(0, 9, "bca")]
    [InlineData(2, 0, "cab")]
    [InlineData(2, 1, "acb")]
    [InlineData(1, null, "abc")]
    public void The_others_make_room_and_a_drop_keeps_it(int row, int? index, string expected)
    {
        var drag = new DeviceDrag(Game, Game.Devices[row]);
        drag.MoveTo(index);
        Assert.Equal(expected, Shown);
        Assert.Equal(0, _rig.Edits);
        Assert.True(((DeviceRow)drag.Slot).IsHeld);

        drag.Drop();
        Assert.Equal(expected, Shown);
        Assert.Equal(expected == "abc" ? 0 : 1, _rig.Edits);

        drag.Settle();
        Assert.All(Game.Devices, d => Assert.False(d.IsHeld));
    }

    [Fact]
    public void Cancelling_puts_it_back()
    {
        var drag = new DeviceDrag(Game, Game.Devices[0]);
        drag.MoveTo(2);
        drag.Cancel();

        Assert.Equal("abc", Shown);
        Assert.Equal(0, _rig.Edits);
    }

    [Fact]
    public void Only_a_new_place_moves_the_slot()
    {
        var drag = new DeviceDrag(Game, Game.Devices[0]);
        Assert.False(drag.WouldMove(0));
        Assert.True(drag.WouldMove(1));

        drag.MoveTo(1);
        Assert.False(drag.WouldMove(1));
        Assert.True(drag.WouldMove(null));
    }

    [Fact]
    public void A_refresh_does_not_disturb_it()
    {
        var drag = new DeviceDrag(Game, Game.Devices[0]);
        drag.MoveTo(1);
        _rig.Show(Channel(ChannelId.Game, [Device("a"), Device("h", enabled: false), Device("b", inUse: true), Device("c")]));

        Assert.Equal("bac", Shown);
        Assert.True(Game.Devices[0].IsInUse);
        Assert.True(Game.Devices[1].IsHeld);
    }

    [Fact]
    public void A_device_that_disappears_can_still_be_let_go()
    {
        var drag = new DeviceDrag(Game, Game.Devices[0]);
        drag.MoveTo(1);
        _rig.Show(Channel(ChannelId.Game, [Device("b"), Device("c")]));
        drag.MoveTo(2);
        drag.Drop();
        drag.Settle();

        Assert.Equal("bc", Shown);
    }

    [Fact]
    public void A_lone_device_has_nowhere_to_go()
    {
        _rig.Show(Channel(ChannelId.Game, [Device("a")]));
        var drag = new DeviceDrag(Game, Game.Devices[0]);

        Assert.False(drag.WouldMove(3));
    }
}

public class AppDragTests
{
    private static readonly AppView Music = new("music.exe", "Music", true, false);

    private readonly Rig _rig = new(
        Channel(ChannelId.Master, apps: [Music]),
        Channel(ChannelId.Game, apps: [new AppView("a.exe", "Alpha", true, false), new AppView("z.exe", "Zulu", true, false)]));

    private readonly AppDrag _drag;

    public AppDragTests() => _drag = new AppDrag(Master, Master.Apps[0]);

    private ChannelViewModel Master => _rig.Main.Master;

    private ChannelViewModel Game => _rig.Main.Game;

    private static string Apps(ChannelViewModel channel) => string.Join(',', channel.Apps.Select(a => a.Name));

    [Fact]
    public void Its_own_place_is_the_first_slot()
    {
        Assert.Same(Master.Apps[0], _drag.Slot);
        Assert.True(Master.Apps[0].IsHeld);
        Assert.True(Master.Apps[0].IsLanding);
        Assert.True(Master.IsDropTarget);
    }

    [Fact]
    public void The_channel_under_it_opens_a_slot()
    {
        Assert.True(_drag.WouldMove(Game));
        _drag.MoveOver(Game);

        Assert.False(_drag.WouldMove(Game));
        Assert.Equal("Alpha,Music,Zulu", Apps(Game));
        Assert.Same(Game.Apps[1], _drag.Slot);
        Assert.True(Game.Apps[1] is { IsHeld: true, IsLanding: true });
        Assert.True(Master.Apps[0] is { IsHeld: true, IsLanding: false });
        Assert.True(Game.IsDropTarget);
        Assert.False(Master.IsDropTarget);
        Assert.Equal(0, _rig.Edits);
    }

    [Fact]
    public void The_mic_and_the_space_outside_send_it_back()
    {
        foreach (var elsewhere in new[] { _rig.Main.Mic, null })
        {
            _drag.MoveOver(Game);
            _drag.MoveOver(elsewhere);

            Assert.Equal("Alpha,Zulu", Apps(Game));
            Assert.Empty(_rig.Main.Mic.Apps);
            Assert.Same(Master.Apps[0], _drag.Slot);
            Assert.True(Master.Apps[0].IsLanding);
        }
    }

    [Fact]
    public void A_drop_pins_it_and_shows_it_at_once()
    {
        _drag.MoveOver(Game);
        _drag.Drop();

        Assert.Equal(ChannelId.Game, _rig.Settings.ChannelFor(Music.Key));
        Assert.Equal("Alpha,Music,Zulu", Apps(Game));
        Assert.Empty(Master.Apps);
        Assert.False(Game.IsDropTarget);

        _drag.Settle();
        Assert.True(Game.Apps[1] is { IsHeld: false, IsLanding: false });
    }

    [Fact]
    public void A_drop_where_it_was_changes_nothing()
    {
        _drag.Drop();
        _drag.Settle();

        Assert.Equal(0, _rig.Edits);
        Assert.True(Master.Apps[0] is { IsHeld: false, IsLanding: false });
        Assert.False(Master.IsDropTarget);
    }

    [Fact]
    public void Cancelling_puts_it_back()
    {
        _drag.MoveOver(Game);
        _drag.Cancel();
        _drag.Settle();

        Assert.Equal("Alpha,Zulu", Apps(Game));
        Assert.Equal("Music", Apps(Master));
        Assert.False(Master.Apps[0].IsHeld);
        Assert.False(Master.IsDropTarget);
        Assert.Equal(0, _rig.Edits);
    }
}
