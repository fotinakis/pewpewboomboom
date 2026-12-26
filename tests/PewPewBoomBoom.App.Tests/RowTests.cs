using PewPewBoomBoom.App.ViewModels;
using PewPewBoomBoom.Core;
using static PewPewBoomBoom.App.Tests.Rig;

namespace PewPewBoomBoom.App.Tests;

public class DeviceRowTests
{
    private readonly List<(string Id, bool Enabled)> _sent = [];

    private DeviceRow Row(DeviceView view) => new(ChannelId.Game, view, (id, enabled) => _sent.Add((id, enabled)));

    [Fact]
    public void Add_and_remove_name_the_device()
    {
        var row = Row(Device("a"));
        row.Add.Execute(null);
        row.Remove.Execute(null);

        Assert.Equal([("a", true), ("a", false)], _sent);
        Assert.Equal("Add Game: a", row.AddName);
        Assert.Equal("Remove Game: a", row.RemoveName);
    }

    [Fact]
    public void Only_real_changes_are_announced()
    {
        var row = Row(Device("a"));
        var count = 0;
        row.PropertyChanged += (_, _) => count++;

        row.Update(Device("a"));
        Assert.Equal(0, count);
        row.Update(Device("a", inUse: true));
        Assert.Equal(1, count);
        Assert.True(row.IsInUse);
    }
}

public class AppRowTests
{
    [Fact]
    public void The_menu_pins_to_each_channel()
    {
        var settings = new MixerSettings();
        var row = new AppRow(new AppView("game.exe", "Game", true, false), change => settings = change(settings));

        row.ToGame.Execute(null);
        Assert.Equal(ChannelId.Game, settings.ChannelFor("game.exe"));
        row.ToChat.Execute(null);
        Assert.Equal(ChannelId.Chat, settings.ChannelFor("game.exe"));
        row.ToAux.Execute(null);
        Assert.Equal(ChannelId.Aux, settings.ChannelFor("game.exe"));
        row.ToMaster.Execute(null);
        Assert.Equal(ChannelId.Master, settings.ChannelFor("game.exe"));
        Assert.Equal(ChannelId.Master, settings.Pins["game.exe"].Channel);
    }

    [Fact]
    public void Pinning_tells_when_it_is_made()
    {
        Func<MixerSettings, MixerSettings>? sent = null;
        var applied = 0;
        new AppRow(new AppView("game.exe", "Game", true, false), change => sent = change).PinTo(ChannelId.Game, () => applied++);

        Assert.Equal(0, applied);
        sent!(new MixerSettings());
        Assert.Equal(1, applied);
    }

    [Fact]
    public void Updates_show_the_new_state()
    {
        var row = new AppRow(new AppView("a.exe", "A", true, false), _ => { });
        row.Update(new AppView("a.exe", "A", false, true));

        Assert.False(row.IsRunning);
        Assert.True(row.NeedsRestart);
    }
}
