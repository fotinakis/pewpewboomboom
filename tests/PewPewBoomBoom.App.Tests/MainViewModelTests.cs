using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.App.Tests;

public class MainViewModelTests
{
    private readonly Rig _rig = new();

    [Fact]
    public void Each_channel_shows_its_own_view()
    {
        _rig.Show(Rig.Channel(ChannelId.Master, volume: 0.1), Rig.Channel(ChannelId.Game, volume: 0.2), Rig.Channel(ChannelId.Chat, volume: 0.3), Rig.Channel(ChannelId.Mic, volume: 0.4), Rig.Channel(ChannelId.Aux, volume: 0.6));

        var main = _rig.Main;
        Assert.Equal([10, 20, 30, 40, 60], new[] { main.Master, main.Game, main.Chat, main.Mic, main.Aux }.Select(c => c.Volume));
        Assert.Equal(0, _rig.Edits);
    }

    [Fact]
    public void Balance_appears_only_with_a_dial()
    {
        Assert.False(_rig.Main.HasBalance);
        _rig.Show(new BalanceView(true, 0.25), true, true);
        Assert.True(_rig.Main.HasBalance);
        Assert.True(_rig.Main.IsBalanceActive);
        Assert.Equal(25, _rig.Main.BalancePosition);
        _rig.Show(new BalanceView(false, 0.25), true, true);
        Assert.False(_rig.Main.IsBalanceActive);
    }

    [Fact]
    public void Aux_can_be_hidden()
    {
        _rig.Main.ShowAux = false;
        Assert.False(_rig.Settings.ShowAux);

        _rig.Show(null, true, true);
        Assert.True(_rig.Main.ShowAux);
        Assert.Equal(1, _rig.Edits);
    }

    [Fact]
    public void Start_with_Windows_uses_the_registration()
    {
        Assert.False(_rig.Main.StartWithWindows);
        _rig.Main.StartWithWindows = true;
        Assert.True(_rig.Startup.IsEnabled);
    }

    [Fact]
    public void Missing_routing_is_shown()
    {
        Assert.True(_rig.Main.RoutingAvailable);
        _rig.Show(null, true, false);
        Assert.False(_rig.Main.RoutingAvailable);
    }
}
