using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Tests;

public class SettingsEditorTests
{
    private static readonly MixerSettings Start = Build.Settings((ChannelId.Game, ["a", "b", "c"]), (ChannelId.Chat, ["a", "b"]));

    private static IEnumerable<string> Enabled(MixerSettings settings, ChannelId channel) => settings[channel].Devices.Where(d => d.Enabled).Select(d => d.Id);

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0.3, 0.3)]
    [InlineData(5, 1)]
    public void Volume_stays_in_range(double requested, double expected) =>
        Assert.Equal(expected, SettingsEditor.SetVolume(Start, ChannelId.Game, requested)[ChannelId.Game].Volume);

    [Fact]
    public void Mute_and_disable_affect_one_channel()
    {
        var settings = SettingsEditor.SetMuted(SettingsEditor.SetDeviceEnabled(Start, ChannelId.Game, "a", false), ChannelId.Game, true);
        Assert.True(settings[ChannelId.Game].Muted);
        Assert.Equal(["b", "c"], Enabled(settings, ChannelId.Game));
        Assert.False(settings[ChannelId.Chat].Muted);
        Assert.Equal(["a", "b"], Enabled(settings, ChannelId.Chat));
    }

    [Fact]
    public void Enabling_a_device_puts_it_last()
    {
        var disabled = SettingsEditor.SetDeviceEnabled(Start, ChannelId.Game, "a", false);
        Assert.Equal(["b", "c", "a"], Enabled(SettingsEditor.SetDeviceEnabled(disabled, ChannelId.Game, "a", true), ChannelId.Game));

        // One that is already enabled keeps its place.
        Assert.Same(Start, SettingsEditor.SetDeviceEnabled(Start, ChannelId.Game, "a", true));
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
