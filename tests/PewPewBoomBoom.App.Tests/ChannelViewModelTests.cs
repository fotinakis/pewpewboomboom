using PewPewBoomBoom.App.ViewModels;
using PewPewBoomBoom.Core;
using static PewPewBoomBoom.App.Tests.Rig;

namespace PewPewBoomBoom.App.Tests;

public class ChannelViewModelTests
{
    private MixerSettings _settings = new MixerSettings().With(ChannelId.Game, c => c with
    {
        Devices = [new DeviceEntry("a", "a", "a"), new DeviceEntry("h", "h", "h", Enabled: false), new DeviceEntry("b", "b", "b"), new DeviceEntry("c", "c", "c")],
    });

    private readonly ChannelViewModel _game;
    private int _edits;

    public ChannelViewModelTests()
    {
        _game = new ChannelViewModel(ChannelId.Game, change =>
        {
            _edits++;
            _settings = change(_settings);
        });
        _game.Update(Channel(ChannelId.Game, [Device("a"), Device("h", enabled: false), Device("b"), Device("c")]));
    }

    private string Order => string.Concat(_settings[ChannelId.Game].Devices.Select(d => d.Id));

    private string Shown => string.Concat(_game.Devices.Select(d => d.Id));

    [Fact]
    public void Showing_a_view_does_not_edit_anything()
    {
        _game.Update(Channel(ChannelId.Game, volume: 0.3, muted: true));

        Assert.Equal(30, _game.Volume);
        Assert.Equal("30%", _game.VolumeText);
        Assert.True(_game.IsMuted);
        Assert.Equal(0, _edits);
    }

    [Fact]
    public void Moving_the_fader_sets_the_volume()
    {
        _game.Volume = 42.4;

        Assert.Equal(0.42, _settings[ChannelId.Game].Volume, 6);
        Assert.Equal("42%", _game.VolumeText);
    }

    [Fact]
    public void Older_levels_do_not_pull_a_moving_fader_back()
    {
        _game.Volume = 60;
        _game.Volume = 70;
        _game.Update(Channel(ChannelId.Game, volume: 0.6));
        Assert.Equal(70, _game.Volume);

        _game.Update(Channel(ChannelId.Game, volume: 0.7));
        _game.Update(Channel(ChannelId.Game, volume: 0.2));
        Assert.Equal(20, _game.Volume);
    }

    [Fact]
    public void Older_views_do_not_pull_a_moved_device_back()
    {
        var sent = new List<Func<MixerSettings, MixerSettings>>();
        var game = new ChannelViewModel(ChannelId.Game, sent.Add);
        string Order() => string.Concat(game.Devices.Select(d => d.Id));
        var before = Channel(ChannelId.Game, [Device("a"), Device("b")]);
        game.Update(before);

        game.MoveDevice("a", "b", below: true);
        Assert.Equal("ba", Order());
        game.Update(before);
        Assert.Equal("ba", Order());

        sent[0](_settings);
        game.Update(before);
        Assert.Equal("ab", Order());
    }

    [Fact]
    public void Mute_is_sent_once()
    {
        _game.IsMuted = true;
        _game.IsMuted = true;

        Assert.True(_settings[ChannelId.Game].Muted);
        Assert.Equal(1, _edits);
    }

    [Fact]
    public void Devices_the_channel_may_use_are_numbered_and_the_others_are_on_offer()
    {
        Assert.Equal("abc", Shown);
        Assert.Equal([1, 2, 3], _game.Devices.Select(d => d.Number));
        Assert.Equal("h", Assert.Single(_game.OtherDevices).Id);

        _game.Update(Channel(ChannelId.Game, [Device("b"), Device("a"), Device("h"), Device("c", enabled: false)]));
        Assert.Equal("bah", Shown);
        Assert.Equal([1, 2, 3], _game.Devices.Select(d => d.Number));
        Assert.Equal("c", Assert.Single(_game.OtherDevices).Id);
    }

    [Fact]
    public void Shows_the_device_in_use()
    {
        Assert.Equal("None", _game.DeviceName);
        Assert.Null(_game.DeviceFullName);

        var announced = new List<string?>();
        _game.PropertyChanged += (_, e) => announced.Add(e.PropertyName);
        _game.Update(Channel(ChannelId.Game, [Device("a", available: false), Device("b", inUse: true)]));
        Assert.Equal("b", _game.DeviceName);
        Assert.Equal("b (Full)", _game.DeviceFullName);
        Assert.Contains(nameof(_game.DeviceName), announced);
        Assert.Contains(nameof(_game.DeviceFullName), announced);
    }

    [Theory]
    [InlineData(0, "ahbc")]
    [InlineData(1, "bahc")]
    [InlineData(2, "cahb")]
    public void Using_a_device_puts_it_first(int row, string expected)
    {
        _game.UseDevice(_game.Devices[row]);

        Assert.Equal(expected, Order);
        Assert.Equal(expected.Replace("h", ""), Shown);
    }

    [Fact]
    public void Adding_and_removing_show_at_once()
    {
        _game.OtherDevices[0].Add.Execute(null);
        Assert.Equal("abch", Shown);
        Assert.Empty(_game.OtherDevices);
        Assert.True(_settings[ChannelId.Game].Devices[^1] is { Id: "h", Enabled: true });

        _game.Devices[0].Remove.Execute(null);
        Assert.Equal("bch", Shown);
        Assert.Equal("a", Assert.Single(_game.OtherDevices).Id);
        Assert.True(_settings[ChannelId.Game].Devices[^1] is { Id: "a", Enabled: false });
    }

    [Fact]
    public void Devices_on_offer_do_not_move()
    {
        _game.MoveDevice(_game.OtherDevices[0], 1);
        _game.UseDevice(_game.OtherDevices[0]);
        _game.MoveDevice(_game.Devices[2], 1);

        Assert.Equal(0, _edits);
    }

    [Theory]
    [InlineData("c", "a", false, "cahb")]
    [InlineData("a", "b", true, "hbac")]
    [InlineData("a", "c", true, "hbca")]
    [InlineData("b", "a", true, "abhc")]
    [InlineData("a", "missing", true, "ahbc")]
    public void Dropping_a_device_reorders_it(string device, string target, bool below, string expected)
    {
        _game.MoveDevice(device, target, below);

        Assert.Equal(expected, Order);
    }

    [Theory]
    [InlineData(0, 1, "hbac")]
    [InlineData(2, -1, "ahcb")]
    [InlineData(0, -1, "ahbc")]
    [InlineData(2, 1, "ahbc")]
    public void Steps_move_past_one_enabled_device(int row, int step, string expected)
    {
        _game.MoveDevice(_game.Devices[row], step);

        Assert.Equal(expected, Order);
    }

    [Fact]
    public void Only_the_mic_takes_no_apps_and_has_no_eq()
    {
        Assert.Equal([ChannelId.Mic], Channels.All.Where(id => !new ChannelViewModel(id, _ => { }).AcceptsApps));
        Assert.Equal([ChannelId.Mic], Channels.All.Where(id => !new ChannelViewModel(id, _ => { }).SupportsEq));
    }
}
