using PewPewBoomBoom.App.ViewModels;
using PewPewBoomBoom.Core;
using static PewPewBoomBoom.App.Tests.Rig;

namespace PewPewBoomBoom.App.Tests;

public class DeviceRowTests
{
    private MixerSettings _settings = Channels.All.Aggregate(new MixerSettings(), (s, id) => s.With(id, c => c with { Devices = [new DeviceEntry("a", "a", "a")] }));

    private DeviceRow Row(DeviceView view) => new(ChannelId.Game, view, change => _settings = change(_settings));

    [Fact]
    public void The_toggle_changes_only_its_channel()
    {
        Row(Device("a")).IsEnabled = false;

        Assert.False(_settings[ChannelId.Game].Devices[0].Enabled);
        Assert.True(_settings[ChannelId.Chat].Devices[0].Enabled);
    }

    [Fact]
    public void Hiding_works_for_one_channel_or_all()
    {
        var row = Row(Device("a"));
        Assert.Equal("Disable device for this channel", row.HideText);
        Assert.Equal("Disable device for all channels", row.HideEverywhereText);

        row.ToggleHidden.Execute(null);
        Assert.Equal([ChannelId.Game], Channels.All.Where(id => _settings[id].Devices[0].Hidden));

        row.ToggleHiddenEverywhere.Execute(null);
        Assert.All(Channels.All, id => Assert.True(_settings[id].Devices[0].Hidden));
    }

    [Fact]
    public void A_hidden_device_can_be_shown_again()
    {
        var row = Row(Device("a"));
        row.ToggleHiddenEverywhere.Execute(null);
        row.Update(Device("a", hidden: true));
        Assert.Equal("Enable device for this channel", row.HideText);
        Assert.Equal("Enable device for all channels", row.HideEverywhereText);

        row.ToggleHiddenEverywhere.Execute(null);
        Assert.All(Channels.All, id => Assert.False(_settings[id].Devices[0].Hidden));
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
