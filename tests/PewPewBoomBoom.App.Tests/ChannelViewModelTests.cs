using PewPewBoomBoom.App.ViewModels;
using PewPewBoomBoom.Core;
using static PewPewBoomBoom.App.Tests.Rig;

namespace PewPewBoomBoom.App.Tests;

public class ChannelViewModelTests
{
    private MixerSettings _settings = new MixerSettings().With(ChannelId.Game, c => c with
    {
        Devices = [new DeviceEntry("a", "a", "a"), new DeviceEntry("h", "h", "h", Hidden: true), new DeviceEntry("b", "b", "b"), new DeviceEntry("c", "c", "c")],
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
        _game.Update(Channel(ChannelId.Game, [Device("a"), Device("h", hidden: true), Device("b"), Device("c")]));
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
    public void Hidden_devices_have_their_own_list_only_when_expanded()
    {
        Assert.Equal("abc", Shown);
        Assert.Empty(_game.HiddenDevices);
        Assert.True(_game.CanExpand);
        Assert.Equal("Show all", _game.ExpandText);

        _game.IsExpanded = true;
        Assert.Equal("abc", Shown);
        Assert.Equal("h", Assert.Single(_game.HiddenDevices).Id);
        Assert.Equal("Show less", _game.ExpandText);

        _game.IsExpanded = false;
        Assert.Empty(_game.HiddenDevices);
    }

    [Fact]
    public void Showing_a_hidden_device_moves_it_to_the_main_list()
    {
        _game.IsExpanded = true;
        _game.Update(Channel(ChannelId.Game, [Device("a"), Device("h"), Device("b"), Device("c", hidden: true)]));

        Assert.Equal("ahb", Shown);
        Assert.Equal("c", Assert.Single(_game.HiddenDevices).Id);
    }

    [Fact]
    public void Showing_the_last_hidden_device_closes_the_list()
    {
        _game.IsExpanded = true;
        _game.Update(Channel(ChannelId.Game, [Device("a"), Device("h")]));
        Assert.False(_game.IsExpanded);

        _game.Update(Channel(ChannelId.Game, [Device("a"), Device("h", hidden: true)]));
        Assert.Empty(_game.HiddenDevices);
    }

    [Fact]
    public void Hidden_devices_do_not_step()
    {
        _game.IsExpanded = true;
        _game.MoveDevice(_game.HiddenDevices[0], 1);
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
    public void Steps_move_past_one_visible_device(int row, int step, string expected)
    {
        _game.MoveDevice(_game.Devices[row], step);

        Assert.Equal(expected, Order);
    }

    [Fact]
    public void Only_the_mic_takes_no_apps() =>
        Assert.Equal([ChannelId.Mic], Channels.All.Where(id => !new ChannelViewModel(id, _ => { }).AcceptsApps));
}
