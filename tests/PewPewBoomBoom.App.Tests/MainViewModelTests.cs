using PewPewBoomBoom.Core;
using PewPewBoomBoom.Core.Updates;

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
    public void Only_one_list_of_devices_is_open()
    {
        _rig.Main.Game.IsChoosing = true;
        _rig.Main.Chat.IsChoosing = true;

        Assert.Equal([ChannelId.Chat], _rig.Main.Channels.Where(c => c.IsChoosing).Select(c => c.Id));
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
    public void Batteries_are_announced_only_when_they_change()
    {
        var changes = 0;
        _rig.Main.PropertyChanged += (_, e) => changes += e.PropertyName == "Batteries" ? 1 : 0;
        Assert.Empty(_rig.Main.Batteries);

        _rig.Batteries = [new BatteryView("Headset", 82)];
        _rig.Show();
        Assert.Equal([new BatteryView("Headset", 82)], _rig.Main.Batteries);
        _rig.Batteries = [new BatteryView("Headset", 82)];
        _rig.Show();
        Assert.Equal(1, changes);

        _rig.Batteries = [];
        _rig.Show();
        Assert.Empty(_rig.Main.Batteries);
        Assert.Equal(2, changes);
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

    [Theory]
    [InlineData(UpdateStage.None, false, false, false, false)]
    [InlineData(UpdateStage.Checking, false, false, false, false)]
    [InlineData(UpdateStage.UpToDate, false, false, false, false)]
    [InlineData(UpdateStage.CheckFailed, false, false, false, false)]
    [InlineData(UpdateStage.Available, true, true, false, false)]
    [InlineData(UpdateStage.Downloading, true, false, true, false)]
    [InlineData(UpdateStage.Failed, true, true, false, true)]
    public void The_update_button_follows_the_update(UpdateStage stage, bool shown, bool enabled, bool progress, bool failed)
    {
        Assert.False(_rig.Main.HasUpdate);
        _rig.Main.ShowUpdate(new UpdateStatus(stage, 40));
        Assert.Equal((shown, enabled, progress, failed), (_rig.Main.HasUpdate, _rig.Main.CanInstallUpdate, _rig.Main.IsDownloadingUpdate, _rig.Main.UpdateFailed));
        Assert.Equal(40, _rig.Main.UpdateProgress);
    }

    [Theory]
    [InlineData(UpdateStage.Available, false, false, false)]
    [InlineData(UpdateStage.Checking, true, false, false)]
    [InlineData(UpdateStage.UpToDate, false, true, false)]
    [InlineData(UpdateStage.CheckFailed, false, false, true)]
    public void A_check_shows_its_answer(UpdateStage stage, bool checking, bool upToDate, bool failed)
    {
        _rig.Main.CheckForUpdates.Execute(null);
        Assert.Equal(1, _rig.Checks);
        _rig.Main.ShowUpdate(new UpdateStatus(stage));
        Assert.Equal((checking, upToDate, failed), (_rig.Main.IsCheckingForUpdates, _rig.Main.IsUpToDate, _rig.Main.UpdateCheckFailed));
    }
}
