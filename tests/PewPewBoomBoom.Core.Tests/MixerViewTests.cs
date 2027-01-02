using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Tests;

public class MixerViewTests
{
    private static MixerView View(MixerSettings settings, DeviceExtraState[]? extras = null, AudioSession[]? sessions = null, string[]? stuck = null, AudioDevice[]? devices = null) =>
        MixerViewBuilder.Build(settings, devices ?? [], new HashSet<string> { "s" }, Build.Targets(game: "s"), extras ?? [], AppSessions.ByApp(sessions ?? []), (stuck ?? []).ToHashSet(), true);

    private static ChannelView Channel(MixerView view, ChannelId id) => view.Channels.Single(c => c.Id == id);

    [Fact]
    public void Devices_keep_their_order_and_show_their_state()
    {
        var devices = Channel(View(Build.Settings((ChannelId.Game, ["h", "s"]))), ChannelId.Game).Devices;
        Assert.Equal([new DeviceView("h", "h", "h", true, false, false), new DeviceView("s", "s", "s", true, true, true)], devices);
    }

    [Fact]
    public void Shows_running_apps_and_pins_that_are_not_running()
    {
        var settings = SettingsEditor.PinApp(SettingsEditor.PinApp(new MixerSettings(), "g.exe", "Game", ChannelId.Game), "z.exe", "Zed", ChannelId.Game);
        var view = View(settings, sessions: [Build.Session(1, "z.exe", "s"), Build.Session(2, "a.exe", "s")], stuck: ["z.exe"]);
        Assert.Equal([new AppView("g.exe", "Game", false, false), new AppView("z.exe", "z.exe", true, true)], Channel(view, ChannelId.Game).Apps);
        Assert.Equal(["a.exe"], Channel(view, ChannelId.Master).Apps.Select(a => a.Key));
    }

    [Fact]
    public void Master_lists_a_pinned_app_only_while_it_runs()
    {
        var settings = SettingsEditor.PinApp(new MixerSettings(), "a.exe", "A", ChannelId.Master);
        Assert.Empty(Channel(View(settings), ChannelId.Master).Apps);
        Assert.Equal(["a.exe"], Channel(View(settings, sessions: [Build.Session(1, "a.exe", "s")]), ChannelId.Master).Apps.Select(a => a.Key));
    }

    [Theory]
    [InlineData(1, 1, 0.5)]
    [InlineData(0, 1, 1)]
    [InlineData(1, 0, 0)]
    [InlineData(1, 0.5, 0.25)]
    public void Balance_position_follows_the_dial(double game, double chat, double position) =>
        Assert.Equal(new BalanceView(true, position), View(new MixerSettings(), [new(Guid.Empty, true, new BalanceDial(game, chat))]).Balance);

    [Fact]
    public void Balance_is_centered_when_off_and_absent_without_a_dial()
    {
        Assert.Equal(new BalanceView(false, 0.5), View(new MixerSettings(), [new(Guid.Empty, false, new BalanceDial(0, 1))]).Balance);
        Assert.Null(View(new MixerSettings()).Balance);
    }

    [Theory]
    [InlineData(true, 82, true, true)]
    [InlineData(null, 82, true, true)]
    [InlineData(false, 82, true, false)]
    [InlineData(true, null, true, false)]
    [InlineData(true, 82, false, false)]
    public void Battery_is_shown_while_the_headset_is_on_and_reports_it(bool? on, int? percent, bool connected, bool shown)
    {
        var headset = Guid.NewGuid();
        var view = View(
            Build.Settings((ChannelId.Master, ["s", "h"])),
            [new(headset, on, null, percent)],
            devices: [Build.Device("s"), Build.Device("h") with { ContainerId = headset, IsActive = connected }]);
        Assert.Equal(shown ? [new BatteryView("h", 82)] : [], view.Batteries);
    }

    [Fact]
    public void Battery_skips_a_device_without_a_reading()
    {
        var (silent, headset) = (Guid.NewGuid(), Guid.NewGuid());
        var view = View(
            Build.Settings((ChannelId.Master, ["s", "h"])),
            [new(silent, true, null), new(headset, true, null, 40)],
            devices: [Build.Device("s") with { ContainerId = silent }, Build.Device("h") with { ContainerId = headset }]);
        Assert.Equal([new BatteryView("h", 40)], view.Batteries);
    }

    [Fact]
    public void Each_headset_shows_one_battery_in_the_order_of_the_devices()
    {
        var (first, second, mouse) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var view = View(
            Build.Settings((ChannelId.Master, ["b", "s", "a"]), (ChannelId.Game, ["a", "b", "s"]), (ChannelId.Mic, ["b mic"])),
            [new(mouse, null, null, 5), new(first, true, null, 40), new(second, null, null, 70)],
            devices:
            [
                Build.Device("s"),
                Build.Device("a") with { ContainerId = first },
                Build.Device("b") with { ContainerId = second },
                Build.Device("b mic", DeviceFlow.Capture) with { ContainerId = second },
            ]);
        Assert.Equal([new BatteryView("b", 70), new BatteryView("a", 40)], view.Batteries);
    }

    [Theory]
    [InlineData(16, false)]
    [InlineData(15, true)]
    [InlineData(0, true)]
    public void Battery_is_low_from_15_percent(int percent, bool low) => Assert.Equal(low, new BatteryView("h", percent).IsLow);

    [Fact]
    public void Comparer_sees_content_not_references()
    {
        var settings = Build.Settings((ChannelId.Game, ["h", "s"]));
        Assert.True(MixerViewComparer.Same(View(settings), View(settings)));
        Assert.True(MixerViewComparer.Same(null, null));
        Assert.False(MixerViewComparer.Same(null, View(settings)));
        Assert.False(MixerViewComparer.Same(View(settings), View(SettingsEditor.SetVolume(settings, ChannelId.Game, 0.2))));
        Assert.False(MixerViewComparer.Same(View(settings), View(SettingsEditor.MoveDevice(settings, ChannelId.Game, "h", null))));
        Assert.False(MixerViewComparer.Same(View(settings), View(settings) with { RoutingAvailable = false }));
        Assert.False(MixerViewComparer.Same(View(settings), View(settings) with { Batteries = [new BatteryView("h", 50)] }));
        Assert.False(MixerViewComparer.Same(View(settings), View(SettingsEditor.SetEqPreset(settings, ChannelId.Game, EqPresets.OverwatchId))));
        var withEq = SettingsEditor.SetEqPreset(settings, ChannelId.Game, EqPresets.OverwatchId);
        Assert.True(MixerViewComparer.Same(View(withEq), View(withEq)));
        Assert.False(MixerViewComparer.Same(View(withEq), View(SettingsEditor.SetEqTilt(withEq, ChannelId.Game, new EqTilt(1.0)))));
    }

    [Fact]
    public void Render_channels_expose_resolved_eq_and_mic_eq_is_null()
    {
        var settings = SettingsEditor.PinApp(new MixerSettings(), "overwatch.exe", "Overwatch", ChannelId.Game);
        settings = SettingsEditor.SetEqEnabled(settings, ChannelId.Game, true);
        var view = View(settings, sessions: [Build.Session(1, "overwatch.exe", "s")]);

        Assert.Null(Channel(view, ChannelId.Mic).Eq);
        var gameEq = Channel(view, ChannelId.Game).Eq;
        Assert.NotNull(gameEq);
        Assert.True(gameEq.IsEnabled);
        Assert.True(gameEq.IsActive);
        Assert.Equal(EqPresets.OverwatchId, gameEq.PresetId);
        Assert.Equal("overwatch.exe", gameEq.AutoMatchedGameKey);
    }
}
