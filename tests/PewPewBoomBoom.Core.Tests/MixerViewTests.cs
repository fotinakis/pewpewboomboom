using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Tests;

public class MixerViewTests
{
    private static MixerView View(MixerSettings settings, DeviceExtraState[]? extras = null, AudioSession[]? sessions = null, string[]? stuck = null) =>
        MixerViewBuilder.Build(settings, new HashSet<string> { "s" }, Build.Targets(game: "s"), extras ?? [], AppSessions.ByApp(sessions ?? []), (stuck ?? []).ToHashSet(), true);

    private static ChannelView Channel(MixerView view, ChannelId id) => view.Channels.Single(c => c.Id == id);

    [Fact]
    public void Devices_keep_their_order_and_show_their_state()
    {
        var devices = Channel(View(Build.Settings((ChannelId.Game, ["h", "s"]))), ChannelId.Game).Devices;
        Assert.Equal([new DeviceView("h", "h", "h", true, false, false, false), new DeviceView("s", "s", "s", true, false, true, true)], devices);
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
    }
}
