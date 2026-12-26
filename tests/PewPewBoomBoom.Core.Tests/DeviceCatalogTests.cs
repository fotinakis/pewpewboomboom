using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Tests;

public class DeviceCatalogTests
{
    private static AudioDevice Device(string id, string name, DeviceKind kind = DeviceKind.Other, bool isVirtual = false) =>
        new(id, name, name, DeviceFlow.Render, true, kind, isVirtual);

    [Fact]
    public void First_run_puts_headphones_first_then_the_default_and_screens_last()
    {
        var settings = DeviceCatalog.Sync(new MixerSettings(), Build.Snapshot(
            [Device("tv", "TV", DeviceKind.Display), Device("x", "X"), Device("d", "Z default"), Device("h", "Headphones", DeviceKind.Headphones)], render: "d"));
        Assert.Equal(["h", "d", "x", "tv"], settings.Ids(ChannelId.Game));
        Assert.Equal(settings.Ids(ChannelId.Game), settings.Ids(ChannelId.Master));
        Assert.Empty(settings.Ids(ChannelId.Mic));
    }

    [Fact]
    public void Mic_lists_only_mics() =>
        Assert.Equal(["m"], DeviceCatalog.Sync(new MixerSettings(), Build.Snapshot([Build.Device("a"), Build.Device("m", DeviceFlow.Capture)])).Ids(ChannelId.Mic));

    [Fact]
    public void Virtual_devices_start_disabled_unless_nothing_else_exists()
    {
        var mixed = DeviceCatalog.Sync(new MixerSettings(), Build.Snapshot([Device("v", "V", isVirtual: true), Device("r", "R")]));
        Assert.Equal(["v"], mixed[ChannelId.Game].Devices.Where(d => !d.Enabled).Select(d => d.Id));
        var only = DeviceCatalog.Sync(new MixerSettings(), Build.Snapshot([Device("v", "V", isVirtual: true)]));
        Assert.True(only[ChannelId.Game].Devices[0].Enabled);
    }

    [Fact]
    public void New_device_goes_last_and_missing_ones_stay()
    {
        var settings = DeviceCatalog.Sync(Build.Settings((ChannelId.Game, ["b", "gone"])), Build.Snapshot([Device("h", "H", DeviceKind.Headphones), Build.Device("b")]));
        Assert.Equal(["b", "gone", "h"], settings.Ids(ChannelId.Game));
    }

    [Fact]
    public void Same_device_on_another_port_keeps_its_place_and_choices()
    {
        var before = DeviceCatalog.Sync(new MixerSettings(), Build.Snapshot([Device("old", "USB"), Device("x", "X")]));
        before = SettingsEditor.SetDeviceEnabled(before, ChannelId.Game, "old", false);
        var after = DeviceCatalog.Sync(before, Build.Snapshot([Device("new", "USB"), Device("x", "X")]));
        Assert.Equal(["new", "x"], after.Ids(ChannelId.Chat));
        Assert.Equal(["x", "new"], after.Ids(ChannelId.Game));
        Assert.False(after[ChannelId.Game].Devices[1].Enabled);
    }

    [Fact]
    public void Ambiguous_names_are_not_matched()
    {
        var before = DeviceCatalog.Sync(new MixerSettings(), Build.Snapshot([Device("a", "TV"), Device("b", "TV")]));
        Assert.Equal(["a", "b", "c"], DeviceCatalog.Sync(before, Build.Snapshot([Device("c", "TV")])).Ids(ChannelId.Game));
    }

    [Fact]
    public void Nothing_new_returns_the_same_settings_and_renames_are_followed()
    {
        var settings = DeviceCatalog.Sync(new MixerSettings(), Build.Snapshot([Device("a", "A")]));
        Assert.Same(settings, DeviceCatalog.Sync(settings, Build.Snapshot([Device("a", "A")])));
        Assert.Equal("New", DeviceCatalog.Sync(settings, Build.Snapshot([Device("a", "New")]))[ChannelId.Aux].Devices[0].Name);
    }

    [Fact]
    public void Another_port_number_is_the_same_device()
    {
        var before = DeviceCatalog.Sync(new MixerSettings(), Build.Snapshot([Device("old", "Speakers (USB)"), Device("x", "X")]));
        Assert.Equal(["new", "x"], DeviceCatalog.Sync(before, Build.Snapshot([Device("new", "Speakers (2- USB)"), Device("x", "X")])).Ids(ChannelId.Game));
    }

    [Fact]
    public void First_run_prefers_the_real_device_behind_a_virtual_default()
    {
        var settings = DeviceCatalog.Sync(new MixerSettings(), Build.Snapshot(
            [Device("a", "A"), Device("used", "B"), Device("playing", "C"), Device("v", "V", isVirtual: true)],
            [Build.Session(1, "a.exe", "v"), Build.Session(2, "a.exe", "used", playing: false), Build.Session(3, "audiodg.exe", "playing")],
            render: "v"));
        Assert.Equal(["v", "playing", "used", "a"], settings.Ids(ChannelId.Master));
    }
}
