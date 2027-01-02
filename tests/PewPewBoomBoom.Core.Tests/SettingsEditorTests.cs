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

    [Fact]
    public void Eq_edits_apply_to_render_channels_and_ignore_mic()
    {
        var withPreset = SettingsEditor.SetEqPreset(Start, ChannelId.Game, EqPresets.OverwatchId);
        Assert.True(withPreset[ChannelId.Game].Eq.Enabled);
        Assert.Equal(EqPresets.OverwatchId, withPreset[ChannelId.Game].Eq.PresetId);

        var withOverride = SettingsEditor.SetEqPreset(withPreset, ChannelId.Game, EqPresets.BattlefieldId, forGameAppKey: "bf6.exe");
        Assert.Equal(EqPresets.OverwatchId, withOverride[ChannelId.Game].Eq.PresetId);
        Assert.Equal(EqPresets.BattlefieldId, withOverride[ChannelId.Game].Eq.GamePresets["bf6.exe"]);

        var withOff = SettingsEditor.SetEqPreset(withOverride, ChannelId.Game, EqPresets.OffId);
        Assert.True(withOff[ChannelId.Game].Eq.Enabled);
        Assert.Equal(EqPresets.OffId, withOff[ChannelId.Game].Eq.PresetId);

        var withTilt = SettingsEditor.SetEqTilt(Start, ChannelId.Chat, new EqTilt(10, -2, 0));
        Assert.True(withTilt[ChannelId.Chat].Eq.Enabled);
        Assert.Equal(new EqTilt(EqTilt.MaxDb, -2, 0), withTilt[ChannelId.Chat].Eq.Tilt);

        var withBands = SettingsEditor.SetEqBands(Start, ChannelId.Aux, [new EqBand(EqFilterType.Peaking, 500, 20, 0.1)]);
        Assert.True(withBands[ChannelId.Aux].Eq.Enabled);
        Assert.Equal(EqPresets.CustomId, withBands[ChannelId.Aux].Eq.PresetId);
        Assert.Equal(new EqBand(EqFilterType.Peaking, 500, EqBand.MaxGainDb, EqBand.MinQ), Assert.Single(withBands[ChannelId.Aux].Eq.CustomBands));

        var reset = SettingsEditor.ResetChannelEq(SettingsEditor.SetEqTilt(withBands, ChannelId.Aux, new EqTilt(1, 0, 0)), ChannelId.Aux);
        Assert.Equal(EqPresets.OffId, reset[ChannelId.Aux].Eq.PresetId);
        Assert.True(reset[ChannelId.Aux].Eq.Tilt.IsNeutral);
        Assert.True(reset[ChannelId.Aux].Eq.CustomBands.IsDefaultOrEmpty);

        Assert.Same(Start, SettingsEditor.SetEqEnabled(Start, ChannelId.Mic, true));
        Assert.Same(Start, SettingsEditor.SetEqPreset(Start, ChannelId.Mic, EqPresets.OverwatchId));
        Assert.Same(Start, SettingsEditor.SetEqTilt(Start, ChannelId.Mic, new EqTilt(1, 0, 0)));
        Assert.Same(Start, SettingsEditor.SetEqBands(Start, ChannelId.Mic, []));
        Assert.Same(Start, SettingsEditor.ResetChannelEq(Start, ChannelId.Mic));
        Assert.False(SettingsEditor.SetEqAutoSwitchGames(Start, false)[ChannelId.Game].Eq.AutoSwitchGames);
    }
}
