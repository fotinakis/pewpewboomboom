using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Tests;

/// <summary>Whole passes against a pretend Windows.</summary>
public class MixerEngineTests
{
    private static readonly Guid Headset = Guid.NewGuid();
    private readonly FakeAudioSystem _audio = new();
    private readonly FakeExtras _extras = new() { CompanionProcesses = ["vendor.exe"] };
    private readonly ManualTime _time = new();
    private readonly MixerEngine _engine;

    public MixerEngineTests()
    {
        _audio.AddDevice("speakers");
        _audio.AddDevice("headphones", kind: DeviceKind.Headphones, container: Headset);
        _audio.AddDevice("webcam", flow: DeviceFlow.Capture);
        _audio.AddDevice("headset mic", flow: DeviceFlow.Capture, kind: DeviceKind.Headphones, container: Headset);
        _audio.AddApp(1, "game.exe");
        _audio.AddApp(2, "discord.exe");
        _audio.AddApp(3, "discord.exe");
        _audio.AddApp(4, "browser.exe");
        _engine = new MixerEngine(_audio, new MixerSettings(), [_extras], _time);
        Power(true);
        _engine.Edit(s => SettingsEditor.PinApp(SettingsEditor.PinApp(s, "game.exe", "Game", ChannelId.Game), "discord.exe", "Discord", ChannelId.Chat));
        _engine.Reconcile();
    }

    private void Power(bool on, double game = 1, double chat = 1) => _extras.Set(new DeviceExtraState(Headset, on, new BalanceDial(game, chat)));

    private MixerView? FinishGlide()
    {
        _engine.FollowDial();
        _time.Advance(0.1);
        return _engine.FollowDial();
    }

    private void AssertAllOn(string device) => Assert.All(_audio.Sessions, s => Assert.Equal(device, s.DeviceId));

    [Fact]
    public void Everything_follows_the_headset_power()
    {
        AssertAllOn("headphones");
        Assert.Equal("headset mic", _audio.DefaultCapture);

        Power(false);
        _engine.Reconcile();
        Assert.True(_engine.MovedSound);
        AssertAllOn("speakers");
        Assert.Equal("webcam", _audio.DefaultCapture);

        Power(true);
        _engine.Reconcile();
        AssertAllOn("headphones");
        Assert.Equal("headset mic", _audio.DefaultCapture);
    }

    [Fact]
    public void Game_can_use_the_speakers_while_the_headset_is_on_and_come_back()
    {
        _engine.Edit(s => SettingsEditor.SetDeviceEnabled(s, ChannelId.Game, "headphones", false));
        _engine.Reconcile();
        Assert.Equal("speakers", _audio.App("game.exe").DeviceId);
        Assert.Equal("headphones", _audio.App("discord.exe").DeviceId);

        _engine.Edit(s => SettingsEditor.MoveDevice(SettingsEditor.SetDeviceEnabled(s, ChannelId.Game, "headphones", true), ChannelId.Game, "headphones", "speakers"));
        _engine.Reconcile();
        AssertAllOn("headphones");
    }

    [Fact]
    public void Toggle_stays_off_through_a_power_cycle()
    {
        _engine.Edit(s => SettingsEditor.SetDeviceEnabled(s, ChannelId.Game, "headphones", false));
        Power(false);
        _engine.Reconcile();
        Power(true);
        _engine.Reconcile();
        Assert.Equal("speakers", _audio.App("game.exe").DeviceId);
    }

    [Fact]
    public void A_settled_mixer_does_nothing()
    {
        _audio.Log.Clear();
        var settings = _engine.Settings;
        _engine.Reconcile();
        Assert.Empty(_audio.Log);
        Assert.False(_engine.MovedSound);
        Assert.Same(settings, _engine.Settings);
    }

    [Fact]
    public void Outside_changes_are_undone_but_not_forever()
    {
        for (var i = 0; i < 20; i++)
        {
            _audio.DefaultRender = "speakers";
            _engine.Reconcile();
        }

        Assert.InRange(_audio.Log.Count(l => l == "default headphones"), 5, 6);
        _time.Advance(11);
        _engine.Reconcile();
        Assert.Equal("headphones", _audio.DefaultRender);
    }

    [Fact]
    public void Dial_and_faders_set_app_volumes()
    {
        _engine.Edit(s => SettingsEditor.SetVolume(SettingsEditor.SetVolume(s, ChannelId.Master, 1), ChannelId.Game, 0.5));
        Power(true, game: 0.5);
        _engine.Reconcile();
        var view = FinishGlide()!;
        Assert.Equal(0.25f, _audio.App("game.exe").Volume, 3);
        Assert.Equal(1f, _audio.App("discord.exe").Volume, 3);
        Assert.Equal(new BalanceView(true, 0.75), view.Balance);
    }

    [Fact]
    public void A_turning_dial_sets_levels_without_reading_Windows_again()
    {
        _audio.CaptureError = new InvalidOperationException("Must not read.");
        foreach (var game in new[] { 0.5, 0.2, 1 })
        {
            Power(true, game);
            var view = FinishGlide();
            Assert.Equal(_engine.Settings[ChannelId.Master].Volume * _engine.Settings[ChannelId.Game].Volume * game, _audio.App("game.exe").Volume, 3);
            Assert.Equal(new BalanceView(true, 0.5 + ((1 - game) / 2)), view!.Balance);
        }

        _audio.Log.Clear();
        _engine.FollowDial();
        Assert.Empty(_audio.Log);
    }

    [Fact]
    public void Volumes_glide_to_the_dial_all_the_way_to_silence()
    {
        _engine.Edit(s => SettingsEditor.SetVolume(SettingsEditor.SetVolume(s, ChannelId.Master, 1), ChannelId.Game, 1));
        _engine.Reconcile();
        Power(true, game: 0);
        Assert.Equal(1, _engine.FollowDial()!.Balance!.Position);
        Assert.True(_engine.IsGliding);
        _time.Advance(0.05);
        _engine.Reconcile();
        Assert.Equal(0.5f, _audio.App("game.exe").Volume, 3);
        _time.Advance(0.0499);
        _engine.FollowDial();
        Assert.InRange(_audio.App("game.exe").Volume, 0.0001f, 0.005f);
        _time.Advance(0.01);
        _engine.FollowDial();
        Assert.Equal(0, _audio.App("game.exe").Volume);
        Assert.False(_engine.IsGliding);
    }

    [Fact]
    public void Anything_besides_the_dial_needs_a_full_pass()
    {
        Assert.Null(new MixerEngine(_audio, _engine.Settings, [_extras]).FollowDial());
        Power(false);
        Assert.Null(_engine.FollowDial());
        Power(true);
        Assert.NotNull(_engine.FollowDial());
        _engine.Edit(s => SettingsEditor.SetVolume(s, ChannelId.Game, 0.5));
        Assert.Null(_engine.FollowDial());
    }

    [Fact]
    public void Battery_is_shown_and_kept_while_the_dial_turns()
    {
        void Charge(int percent, double game) => _extras.Set(new DeviceExtraState(Headset, true, new BalanceDial(game, 1), percent));
        Charge(80, 1);
        Assert.Null(_engine.FollowDial());
        Assert.Equal([new BatteryView("headphones", 80)], _engine.Reconcile().Batteries);
        Charge(80, 0.5);
        Assert.Equal([new BatteryView("headphones", 80)], _engine.FollowDial()!.Batteries);
    }

    [Fact]
    public void Works_with_no_add_ons_and_a_plain_unplug()
    {
        var engine = new MixerEngine(_audio, _engine.Settings);
        _audio.Change("headphones", d => d with { IsActive = false });
        var view = engine.Reconcile();
        AssertAllOn("speakers");
        Assert.Null(view.Balance);
    }

    [Fact]
    public void Companion_apps_are_left_alone()
    {
        _audio.AddApp(9, "vendor.exe", volume: 0.3f);
        var view = _engine.Reconcile();
        Assert.Equal(0.3f, _audio.App("vendor.exe").Volume);
        Assert.DoesNotContain(view.Channels.SelectMany(c => c.Apps), a => a.Key == "vendor.exe");
    }

    [Fact]
    public void New_games_and_voice_apps_are_sorted_until_the_user_moves_them()
    {
        ChannelId Shown(MixerView view, string key) => view.Channels.Single(c => c.Apps.Any(a => a.Key == key)).Id;
        _engine.Edit(s => SettingsEditor.SetVolume(SettingsEditor.SetVolume(s, ChannelId.Master, 1), ChannelId.Game, 0.5));
        _audio.AddApp(7, "shooter.exe");
        _audio.Sessions[^1] = _audio.Sessions[^1] with { AppPath = @"D:\SteamLibrary\steamapps\common\Shooter\shooter.exe" };
        _audio.AddApp(8, "mumble.exe");

        var view = _engine.Reconcile();
        Assert.Equal(ChannelId.Game, Shown(view, "shooter.exe"));
        Assert.Equal(ChannelId.Chat, Shown(view, "mumble.exe"));
        Assert.Equal(0.5f, _audio.App("shooter.exe").Volume, 3);
        Assert.DoesNotContain("shooter.exe", _engine.Settings.Pins.Keys);

        Power(true, game: 0.5);
        Assert.NotNull(FinishGlide());
        Assert.Equal(0.25f, _audio.App("shooter.exe").Volume, 3);

        _engine.Edit(s => SettingsEditor.PinApp(s, "shooter.exe", "Shooter", ChannelId.Master));
        Assert.Equal(ChannelId.Master, Shown(_engine.Reconcile(), "shooter.exe"));
        Assert.Equal(1f, _audio.App("shooter.exe").Volume, 3);
    }

    [Fact]
    public void Missing_routing_is_shown()
    {
        _audio.RoutingAvailable = false;
        Assert.False(_engine.Reconcile().RoutingAvailable);
    }

    [Fact]
    public void A_mic_muted_outside_the_mixer_stays_muted_and_shows_it()
    {
        _audio.Change("headset mic", d => d with { IsMuted = true });
        var view = _engine.Reconcile();
        _engine.Reconcile();
        Assert.True(view.Channels.Single(c => c.Id == ChannelId.Mic).IsMuted);
        Assert.True(_audio.Devices.Single(d => d.Id == "headset mic").IsMuted);

        _engine.Edit(s => SettingsEditor.SetMuted(s, ChannelId.Mic, false));
        Assert.False(_engine.Reconcile().Channels.Single(c => c.Id == ChannelId.Mic).IsMuted);
        Assert.False(_audio.Devices.Single(d => d.Id == "headset mic").IsMuted);
    }

    [Fact]
    public void Turning_a_mic_back_on_unmutes_it()
    {
        MixerSettings All(MixerSettings s, bool on) => SettingsEditor.SetDeviceEnabled(SettingsEditor.SetDeviceEnabled(s, ChannelId.Mic, "headset mic", on), ChannelId.Mic, "webcam", on);
        _engine.Edit(s => All(s, false));
        _engine.Reconcile();
        Assert.True(_audio.Devices.Single(d => d.Id == "headset mic").IsMuted);
        _engine.Edit(s => All(s, true));
        _engine.Reconcile();
        Assert.False(_audio.Devices.Single(d => d.Id == "headset mic").IsMuted);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Restart_is_suggested_only_when_apps_can_be_moved(bool routing)
    {
        _engine.Edit(s => SettingsEditor.SetDeviceEnabled(s, ChannelId.Game, "headphones", false));
        _engine.Reconcile();
        _audio.RoutingAvailable = routing;
        void Stay() => _audio.Sessions[0] = _audio.Sessions[0] with { DeviceId = "headphones" };
        Stay();
        _engine.Reconcile();
        _time.Advance(6);
        Stay();
        Assert.Equal(routing, _engine.Reconcile().Channels.Single(c => c.Id == ChannelId.Game).Apps.Single().NeedsRestart);
    }

    [Fact]
    public void Syncs_resolved_eq_and_app_channels_to_eq_engine()
    {
        var fakeEq = new FakeEqEngine();
        var engine = new MixerEngine(_audio, new MixerSettings(), [_extras], _time, fakeEq);
        _audio.AddApp(10, "overwatch.exe");
        engine.Edit(s => SettingsEditor.SetEqEnabled(SettingsEditor.PinApp(s, "overwatch.exe", "Overwatch", ChannelId.Game), ChannelId.Game, true));

        var view = engine.Reconcile();
        Assert.Equal(EqSystemStatus.Ready, view.EqStatus);
        Assert.NotNull(fakeEq.LastChannels);
        Assert.False(fakeEq.LastChannels.ContainsKey(ChannelId.Mic));
        Assert.Equal(EqPresets.OverwatchId, fakeEq.LastChannels[ChannelId.Game].PresetId);
        Assert.True(fakeEq.LastChannels[ChannelId.Game].IsActive);
        Assert.Equal(ChannelId.Game, fakeEq.LastAppChannels!["overwatch.exe"]);
    }

    private sealed class FakeEqEngine : IEqEngine
    {
        public EqSnapshot Status { get; } = new(EqSystemStatus.Ready, new Dictionary<ChannelId, bool> { [ChannelId.Game] = true });

        public IReadOnlyDictionary<ChannelId, ResolvedChannelEq>? LastChannels { get; private set; }

        public IReadOnlyDictionary<string, ChannelId>? LastAppChannels { get; private set; }

        public void Sync(
            IReadOnlyDictionary<ChannelId, ResolvedChannelEq> channels,
            IReadOnlyDictionary<ChannelId, string?> targets,
            IReadOnlyDictionary<string, ChannelId> appChannels)
        {
            LastChannels = channels;
            LastAppChannels = appChannels;
        }

        public void Dispose()
        {
        }
    }
}
