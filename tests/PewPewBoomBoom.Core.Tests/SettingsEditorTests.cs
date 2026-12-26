using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Tests;

public class SettingsEditorTests
{
    private static readonly MixerSettings Start = Build.Settings((ChannelId.Game, ["a", "b", "c"]), (ChannelId.Chat, ["a", "b"]));

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0.3, 0.3)]
    [InlineData(5, 1)]
    public void Volume_stays_in_range(double requested, double expected) =>
        Assert.Equal(expected, SettingsEditor.SetVolume(Start, ChannelId.Game, requested)[ChannelId.Game].Volume);

    [Fact]
    public void Mute_and_toggle_affect_one_channel()
    {
        var settings = SettingsEditor.SetMuted(SettingsEditor.SetDeviceEnabled(Start, ChannelId.Game, "a", false), ChannelId.Game, true);
        Assert.True(settings[ChannelId.Game].Muted);
        Assert.False(settings[ChannelId.Game].Devices[0].Enabled);
        Assert.False(settings[ChannelId.Chat].Muted);
        Assert.True(settings[ChannelId.Chat].Devices[0].Enabled);
    }

    [Fact]
    public void Hide_for_one_channel_or_for_all()
    {
        var one = SettingsEditor.SetDeviceHidden(Start, ChannelId.Game, "a", true);
        Assert.True(one[ChannelId.Game].Devices[0].Hidden);
        Assert.False(one[ChannelId.Chat].Devices[0].Hidden);

        var all = SettingsEditor.SetDeviceHiddenEverywhere(Start, "a", true);
        Assert.True(all[ChannelId.Game].Devices[0].Hidden);
        Assert.True(all[ChannelId.Chat].Devices[0].Hidden);
        Assert.False(all[ChannelId.Chat].Devices[1].Hidden);
        Assert.DoesNotContain(SettingsEditor.SetDeviceHiddenEverywhere(all, "a", false)[ChannelId.Game].Devices, d => d.Hidden);
    }

    [Fact]
    public void Showing_a_device_switches_it_on()
    {
        var off = Channels.All.Aggregate(Start, (s, id) => SettingsEditor.SetDeviceEnabled(s, id, "a", false));
        var hidden = SettingsEditor.SetDeviceHiddenEverywhere(off, "a", true);
        Assert.False(hidden[ChannelId.Game].Devices[0].Enabled);

        var one = SettingsEditor.SetDeviceHidden(hidden, ChannelId.Game, "a", false);
        Assert.True(one[ChannelId.Game].Devices.Single(d => d.Id == "a").Enabled);
        Assert.False(one[ChannelId.Chat].Devices.Single(d => d.Id == "a").Enabled);

        var all = SettingsEditor.SetDeviceHiddenEverywhere(hidden, "a", false);
        Assert.True(all[ChannelId.Game].Devices.Single(d => d.Id == "a").Enabled);
        Assert.True(all[ChannelId.Chat].Devices.Single(d => d.Id == "a").Enabled);
    }

    [Fact]
    public void Showing_a_hidden_device_puts_it_last()
    {
        var hidden = SettingsEditor.SetDeviceHidden(Start, ChannelId.Game, "a", true);
        Assert.Equal(["a", "b", "c"], hidden.Ids(ChannelId.Game));
        Assert.Equal(["b", "c", "a"], SettingsEditor.SetDeviceHidden(hidden, ChannelId.Game, "a", false).Ids(ChannelId.Game));

        // Where it is already shown, it keeps its place.
        var all = SettingsEditor.SetDeviceHiddenEverywhere(hidden, "a", false);
        Assert.Equal(["b", "c", "a"], all.Ids(ChannelId.Game));
        Assert.Equal(["a", "b"], all.Ids(ChannelId.Chat));
    }

    [Theory]
    [InlineData("c", "a", "c,a,b")]
    [InlineData("a", "c", "b,a,c")]
    [InlineData("a", null, "b,c,a")]
    [InlineData("a", "missing", "b,c,a")]
    [InlineData("b", "b", "a,b,c")]
    [InlineData("missing", "a", "a,b,c")]
    public void Move_changes_the_order(string device, string? before, string expected) =>
        Assert.Equal(expected, string.Join(',', SettingsEditor.MoveDevice(Start, ChannelId.Game, device, before).Ids(ChannelId.Game)));

    [Fact]
    public void Pinning_to_master_is_remembered_and_mic_is_ignored()
    {
        var pinned = SettingsEditor.PinApp(Start, "a.exe", "A", ChannelId.Chat);
        Assert.Equal(new PinnedApp("A", ChannelId.Chat), pinned.Pins["a.exe"]);
        Assert.Same(pinned, SettingsEditor.PinApp(pinned, "a.exe", "A", ChannelId.Mic));
        Assert.Equal(new PinnedApp("A", ChannelId.Master), SettingsEditor.PinApp(pinned, "a.exe", "A", ChannelId.Master).Pins["a.exe"]);
    }

    [Fact]
    public void Unknown_device_changes_nothing() =>
        Assert.Same(Start, SettingsEditor.SetDeviceEnabled(Start, ChannelId.Game, "missing", false));
}
