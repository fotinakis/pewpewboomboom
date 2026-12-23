using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Tests;

public class CorrectionPlannerTests
{
    private static readonly AudioDevice[] Devices = [Build.Device("h"), Build.Device("s"), Build.Device("m", DeviceFlow.Capture), Build.Device("w", DeviceFlow.Capture)];

    private static IReadOnlyList<Correction> Plan(AudioSnapshot snapshot, MixerSettings settings, Dictionary<ChannelId, string?> targets, BalanceDial? dial = null) =>
        CorrectionPlanner.Plan(snapshot, snapshot.Sessions, settings, targets, dial);

    [Fact]
    public void Nothing_to_do_when_Windows_matches()
    {
        var snapshot = Build.Snapshot(Devices, [Build.Session(1, "a.exe", "h")], "h", "m", new() { [1] = null });
        Assert.Empty(Plan(snapshot, new MixerSettings(), Build.Targets(master: "h", mic: "m")));
    }

    [Fact]
    public void Every_process_of_a_pinned_app_moves_after_its_level_is_set()
    {
        var settings = SettingsEditor.SetVolume(SettingsEditor.PinApp(new MixerSettings(), "discord.exe", "Discord", ChannelId.Chat), ChannelId.Chat, 0.5);
        var snapshot = Build.Snapshot(Devices, [Build.Session(1, "discord.exe", "h"), Build.Session(2, "discord.exe", "h")], "h", "m", new() { [1] = null, [2] = "h" });
        Assert.Equal(
            [
                new SetSessionLevel("discord.exe/1/h", new Level(0.5f, false)),
                new SetSessionLevel("discord.exe/2/h", new Level(0.5f, false)),
                new SetProcessDevice(1, "s"),
                new SetProcessDevice(2, "s"),
            ],
            Plan(snapshot, settings, Build.Targets(master: "h", chat: "s", mic: "m")));
    }

    [Fact]
    public void Unpinned_apps_lose_old_choices_and_follow_the_default()
    {
        var snapshot = Build.Snapshot(Devices, [Build.Session(1, "a.exe", "s")], "s", "m", new() { [1] = "s" });
        Assert.Equal([new SetDefaultDevice(DeviceFlow.Render, "h"), new SetProcessDevice(1, null)], Plan(snapshot, new MixerSettings(), Build.Targets(master: "h", mic: "m")));
    }

    [Fact]
    public void Silent_channel_mutes_its_apps_where_they_are()
    {
        var settings = SettingsEditor.PinApp(new MixerSettings(), "g.exe", "G", ChannelId.Game);
        var snapshot = Build.Snapshot(Devices, [Build.Session(1, "g.exe", "s")], "h", "m", new() { [1] = "s" });
        Assert.Equal([new SetSessionLevel("g.exe/1/s", new Level(1, true))], Plan(snapshot, settings, Build.Targets(master: "h", mic: "m")));
    }

    [Fact]
    public void Dial_changes_game_and_chat_only()
    {
        var settings = SettingsEditor.PinApp(new MixerSettings(), "g.exe", "G", ChannelId.Game);
        var snapshot = Build.Snapshot(Devices, [Build.Session(1, "g.exe", "h"), Build.Session(2, "a.exe", "h")], "h", "m", new() { [1] = "h", [2] = null });
        Assert.Equal([new SetSessionLevel("g.exe/1/h", new Level(0.2f, false))], Plan(snapshot, settings, Build.Targets(master: "h", game: "h", mic: "m"), new BalanceDial(0.2, 1)));
    }

    [Fact]
    public void Mic_falls_back_with_its_level()
    {
        var settings = SettingsEditor.SetVolume(new MixerSettings(), ChannelId.Mic, 0.7);
        Assert.Equal([new SetDeviceLevel("w", new Level(0.7f, false)), new SetDefaultDevice(DeviceFlow.Capture, "w")],
            Plan(Build.Snapshot(Devices, render: "h", capture: "m"), settings, Build.Targets(master: "h", mic: "w")));
    }

    [Fact]
    public void With_every_mic_off_the_current_one_is_muted() =>
        Assert.Equal([new SetDeviceLevel("m", new Level(1, true))],
            Plan(Build.Snapshot(Devices, render: "h", capture: "m"), new MixerSettings(), Build.Targets(master: "h")));

    [Fact]
    public void Levels_still_work_without_routing()
    {
        var settings = SettingsEditor.SetVolume(SettingsEditor.PinApp(new MixerSettings(), "g.exe", "G", ChannelId.Game), ChannelId.Game, 0.5);
        var snapshot = Build.Snapshot(Devices, [Build.Session(1, "g.exe", "h")], "h", "m") with { ProcessDevices = null };
        Assert.IsType<SetSessionLevel>(Assert.Single(Plan(snapshot, settings, Build.Targets(master: "h", game: "s", mic: "m"))));
    }

    [Fact]
    public void Keys_identify_the_thing_being_corrected()
    {
        Assert.Equal(new SetProcessDevice(1, "a").Key, new SetProcessDevice(1, "b").Key);
        Assert.NotEqual(new SetDefaultDevice(DeviceFlow.Render, "a").Key, new SetDefaultDevice(DeviceFlow.Capture, "a").Key);
        Assert.NotEqual(new SetDeviceLevel("a", default).Key, new SetSessionLevel("a", default).Key);
    }
}
