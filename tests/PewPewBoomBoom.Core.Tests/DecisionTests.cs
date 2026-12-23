using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Tests;

public class DeviceAvailabilityTests
{
    private static readonly Guid Headset = Guid.NewGuid();

    [Theory]
    [InlineData(true, true)]
    [InlineData(null, true)]
    [InlineData(false, false)]
    public void Headset_power_decides_for_all_its_parts(bool? power, bool expected)
    {
        var snapshot = Build.Snapshot([Build.Device("h") with { ContainerId = Headset }, Build.Device("m", DeviceFlow.Capture) with { ContainerId = Headset }, Build.Device("s")]);
        var available = DeviceAvailability.Find(snapshot, [new DeviceExtraState(Headset, power, null)]);
        Assert.Equal(expected, available.Contains("h"));
        Assert.Equal(expected, available.Contains("m"));
        Assert.Contains("s", available);
    }

    [Fact]
    public void Without_add_ons_Windows_decides() =>
        Assert.Equal(["a"], DeviceAvailability.Find(Build.Snapshot([Build.Device("a"), Build.Device("b") with { IsActive = false }]), []));

    [Fact]
    public void Dial_counts_only_while_the_headset_is_on()
    {
        var dial = new BalanceDial(1, 0.5);
        Assert.Same(dial, DeviceAvailability.ActiveDial([new(Headset, true, dial)]));
        Assert.Null(DeviceAvailability.ActiveDial([new(Headset, false, dial)]));
        Assert.Null(DeviceAvailability.ActiveDial([]));
    }
}

public class TargetSelectorTests
{
    private static readonly MixerSettings Settings = Build.Settings((ChannelId.Game, ["h", "s", "t"]));

    private static string? Game(MixerSettings settings, params string[] available) => TargetSelector.Select(settings, available.ToHashSet())[ChannelId.Game];

    [Fact]
    public void First_available_wins()
    {
        Assert.Equal("h", Game(Settings, "s", "h", "t"));
        Assert.Equal("s", Game(Settings, "s", "t"));
        Assert.Null(Game(Settings));
    }

    [Fact]
    public void Off_and_hidden_devices_are_skipped()
    {
        var settings = SettingsEditor.SetDeviceEnabled(Settings, ChannelId.Game, "h", false);
        Assert.Equal("s", Game(settings, "h", "s", "t"));
        Assert.Equal("t", Game(SettingsEditor.SetDeviceHidden(settings, ChannelId.Game, "s", true), "h", "s", "t"));
    }
}

public class LevelCalculatorTests
{
    private static readonly MixerSettings Settings = SettingsEditor.SetVolume(SettingsEditor.SetVolume(SettingsEditor.SetVolume(SettingsEditor.SetVolume(
        new MixerSettings(), ChannelId.Master, 0.5), ChannelId.Game, 0.8), ChannelId.Chat, 0.6), ChannelId.Mic, 0.9);

    [Fact]
    public void Volume_is_master_times_channel_times_dial()
    {
        var dial = new BalanceDial(0.5, 0.1);
        Assert.Equal(0.2f, LevelCalculator.ForApps(Settings, ChannelId.Game, true, dial).Volume, 4);
        Assert.Equal(0.03f, LevelCalculator.ForApps(Settings, ChannelId.Chat, true, dial).Volume, 4);
        Assert.Equal(0.5f, LevelCalculator.ForApps(Settings, ChannelId.Master, true, dial).Volume, 4);
        Assert.Equal(0.5f, LevelCalculator.ForApps(Settings, ChannelId.Aux, true, dial).Volume, 4);
        Assert.Equal(0.4f, LevelCalculator.ForApps(Settings, ChannelId.Game, true, null).Volume, 4);
    }

    [Fact]
    public void Master_mute_silences_apps_but_not_the_mic()
    {
        var muted = SettingsEditor.SetMuted(Settings, ChannelId.Master, true);
        Assert.True(LevelCalculator.ForApps(muted, ChannelId.Game, true, null).Muted);
        Assert.Equal(new Level(0.9f, false), LevelCalculator.ForMic(muted, true));
    }

    [Fact]
    public void No_device_is_silent()
    {
        Assert.True(LevelCalculator.ForApps(Settings, ChannelId.Aux, false, null).Muted);
        Assert.True(LevelCalculator.ForMic(Settings, false).Muted);
    }

    [Fact]
    public void Tiny_differences_match()
    {
        Assert.True(new Level(0.5f, false).Matches(0.503f, false));
        Assert.False(new Level(0.5f, false).Matches(0.51f, false));
        Assert.False(new Level(0.5f, false).Matches(0.5f, true));
    }
}

public class StartingLevelsTests
{
    private static readonly AudioDevice Loud = Build.Device("h");
    private static readonly AudioDevice Quiet = Build.Device("v") with { VolumeDb = -20 };

    private static MixerSettings Run(AudioSnapshot snapshot, MixerSettings? settings = null) =>
        StartingLevels.Initialize(settings ?? new MixerSettings(), snapshot, Build.Targets(master: "h", mic: "m"));

    [Fact]
    public void Starts_as_loud_as_what_is_playing()
    {
        var settings = Run(Build.Snapshot([Loud, Quiet], [Build.Session(1, "a.exe", "h", volume: 0.4f), Build.Session(2, "b.exe", "v")], "h"));
        Assert.Equal(0.1, settings[ChannelId.Master].Volume);
        Assert.True(settings.LevelsInitialized);
    }

    [Fact]
    public void Never_starts_above_half_or_silent()
    {
        Assert.Equal(0.5, Run(Build.Snapshot([Loud], render: "h"))[ChannelId.Master].Volume);
        Assert.Equal(0.05, Run(Build.Snapshot([Loud, Quiet with { VolumeDb = -90 }], render: "v"))[ChannelId.Master].Volume);
    }

    [Fact]
    public void Mic_keeps_its_level()
    {
        var mic = Build.Device("m", DeviceFlow.Capture) with { Volume = 0.8f, IsMuted = true };
        var settings = Run(Build.Snapshot([Loud, mic], render: "h", capture: "m"));
        Assert.Equal(0.8, settings[ChannelId.Mic].Volume);
        Assert.True(settings[ChannelId.Mic].Muted);
    }

    [Fact]
    public void Runs_once_and_waits_for_a_device()
    {
        var done = new MixerSettings { LevelsInitialized = true };
        Assert.Same(done, Run(Build.Snapshot([Loud], render: "h"), done));
        Assert.False(Run(Build.Snapshot([])).LevelsInitialized);
    }
}

public class AppSessionsTests
{
    [Fact]
    public void Leaves_out_recording_and_companion_sessions()
    {
        var snapshot = Build.Snapshot([Build.Device("s"), Build.Device("m", DeviceFlow.Capture)],
            [Build.Session(1, "a.exe", "s"), Build.Session(1, "a.exe", "m"), Build.Session(2, "vendor.exe", "s"), Build.Session(3, null, "s"), Build.Session(4, "audiodg.exe", "s")]);
        Assert.Equal([1, 3], AppSessions.Managed(snapshot, new HashSet<string> { "vendor.exe" }).Select(s => s.ProcessId));
    }

    [Fact]
    public void Groups_processes_by_app()
    {
        var apps = AppSessions.ByApp([Build.Session(1, "a.exe", "s"), Build.Session(2, "a.exe", "s"), Build.Session(3, null, "s"), Build.Session(0, "x", "s") with { IsSystemSounds = true }]);
        Assert.Equal([1, 2], Assert.Single(apps).Select(s => s.ProcessId));
    }
}

public class DeviceNamesTests
{
    private static string[] Names(params string[] fullNames)
    {
        var entries = fullNames.Select((name, i) => new DeviceEntry($"{i}", name.Split(" (")[0], name)).ToList();
        var names = DeviceNames.Unique(entries);
        Assert.Equal(names, DeviceNames.Unique(entries.AsEnumerable().Reverse()));
        return [.. entries.Select(e => names[e.Id])];
    }

    [Fact]
    public void Shared_names_are_numbered_the_same_in_any_order() =>
        Assert.Equal(["TV", "TV 2", "Desk"], Names("TV (GPU)", "TV (GPU)", "Desk"));

    [Fact]
    public void Plain_parts_show_the_product() =>
        Assert.Equal(["Wireless Headset", "Gaming Monitor", "Webcam (USB) Pro"], Names("Headphones (2- Wireless Headset)", "Gaming Monitor (HDMI Audio)", "Microphone (Webcam (USB) Pro)"));

    [Fact]
    public void Parts_of_one_product_keep_their_own_names() =>
        Assert.Equal(["Speakers", "Headphones"], Names("Speakers (Onboard)", "Headphones (Onboard)"));

    [Theory]
    [InlineData("Speakers (2- USB Audio)", "Speakers (USB Audio)")]
    [InlineData("10- USB Audio", "USB Audio")]
    [InlineData("Type 2- Audio", "Type 2- Audio")]
    public void Port_numbers_are_dropped(string name, string expected) => Assert.Equal(expected, DeviceNames.WithoutPortNumber(name));
}
