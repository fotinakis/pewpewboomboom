using PewPewBoomBoom.Core;
using PewPewBoomBoom.Core.Eq;

namespace PewPewBoomBoom.Tests;

public class EqTests
{
    private static readonly EqCurve Bass = EqPresets.All[1].Curve;

    [Fact]
    public void A_curve_always_has_every_band_in_range()
    {
        Assert.Equal([12, -12, 0, 0, 0, 0, 0, 0, 0, 0], new EqCurve([99, -99, double.NaN]).Gains);
        Assert.Equal(10, new EqCurve(Enumerable.Repeat(1.0, 30)).Gains.Count);
        Assert.Equal(12, EqCurve.Flat.With(9, 40).Gains[9]);
    }

    [Fact]
    public void Curves_with_the_same_gains_are_equal()
    {
        Assert.Equal(EqCurve.Flat, Bass.With(0, 0).With(1, 0).With(2, 0).With(3, 0));
        Assert.Equal(new EqCurve(Bass.Gains).GetHashCode(), Bass.GetHashCode());
        Assert.NotEqual(EqCurve.Flat, Bass);
        Assert.False(Bass.Equals(null));
    }

    [Fact]
    public void Presets_are_recognized_until_a_band_moves()
    {
        Assert.All(EqPresets.All, p => Assert.Same(p, EqPresets.Find(new EqCurve(p.Curve.Gains))));
        Assert.Null(EqPresets.Find(Bass.With(5, 1)));
    }

    [Fact]
    public void Changing_a_curve_switches_the_equalizer_on()
    {
        var moved = SettingsEditor.SetEqGain(new MixerSettings(), ChannelId.Game, 0, 3);
        Assert.Equal(new EqSettings(true, EqCurve.Flat.With(0, 3)), moved[ChannelId.Game].Eq);
        Assert.Equal(EqSettings.Off, moved[ChannelId.Chat].Eq);
        Assert.Equal(new EqSettings(true, Bass), SettingsEditor.SetEqCurve(new MixerSettings(), ChannelId.Chat, Bass)[ChannelId.Chat].Eq);
    }

    [Fact]
    public void Switching_off_keeps_the_curve() =>
        Assert.Equal(new EqSettings(false, Bass), SettingsEditor.SetEqOn(SettingsEditor.SetEqCurve(new MixerSettings(), ChannelId.Game, Bass), ChannelId.Game, false)[ChannelId.Game].Eq);

    [Fact]
    public void The_mic_has_no_equalizer()
    {
        var settings = new MixerSettings();
        Assert.Same(settings, SettingsEditor.SetEqOn(settings, ChannelId.Mic, true));
        Assert.DoesNotContain(ChannelId.Mic, EqPlanner.Plan(settings, []).Gains.Keys);
    }

    [Fact]
    public void Master_comes_on_top_of_the_other_channels()
    {
        var settings = SettingsEditor.SetEqGain(SettingsEditor.SetEqGain(new MixerSettings(), ChannelId.Master, 0, 3), ChannelId.Game, 0, 4);
        settings = SettingsEditor.SetEqOn(SettingsEditor.SetEqGain(settings, ChannelId.Chat, 0, 9), ChannelId.Chat, false);
        var gains = EqPlanner.Plan(settings, []).Gains;
        Assert.Equal([3, 7, 3, 3], new[] { ChannelId.Master, ChannelId.Game, ChannelId.Chat, ChannelId.Aux }.Select(id => gains[id][0]));
    }

    [Fact]
    public void Every_process_of_an_app_gets_its_channel()
    {
        var settings = SettingsEditor.PinApp(new MixerSettings(), "chat.exe", "Chat", ChannelId.Chat);
        var system = Build.Session(0, null, "s") with { IsSystemSounds = true };
        var apps = EqPlanner.Plan(settings, [Build.Session(1, "chat.exe", "s"), Build.Session(1, "chat.exe", "s"), Build.Session(2, "chat.exe", "s"), Build.Session(3, "x.exe", "s"), system]).Apps;
        Assert.Equal([new(1, "s", ChannelId.Chat), new(2, "s", ChannelId.Chat), new(3, "s", ChannelId.Master), new(0, "s", ChannelId.Master)], apps);
    }

    [Fact]
    public void Installs_only_on_outputs_the_user_can_see()
    {
        var settings = Build.Settings((ChannelId.Master, ["a", "hidden", "done", "gone"]), (ChannelId.Game, ["b", "hidden"]), (ChannelId.Mic, ["mic"]));
        settings = SettingsEditor.SetDeviceHiddenEverywhere(settings, "hidden", true);
        AudioDevice[] devices = [Build.Device("a"), Build.Device("b"), Build.Device("hidden"), Build.Device("done"), Build.Device("mic", DeviceFlow.Capture), Build.Device("gone") with { IsActive = false }];
        Assert.Equal(["a", "b"], EqPlanner.OutputsToInstall(settings, devices, id => id == "done" ? EqSupport.Ready : EqSupport.NotInstalled));
    }

    [Fact]
    public void The_mixer_tells_the_equalizer_and_the_screen()
    {
        using var audio = new FakeAudioSystem();
        audio.AddDevice("a");
        audio.AddApp(7, "game.exe");
        var equalizer = new FakeEqualizer();
        var engine = new MixerEngine(audio, new MixerSettings(), equalizer: equalizer);
        engine.Edit(s => SettingsEditor.SetEqCurve(SettingsEditor.PinApp(s, "game.exe", "Game", ChannelId.Game), ChannelId.Game, Bass));

        var before = engine.Reconcile();
        Assert.Equal(new EqView(EqSupport.Ready, true, Bass), before.Channels[(int)ChannelId.Game].Eq);
        Assert.Null(before.Channels[(int)ChannelId.Mic].Eq);
        Assert.Equal(6, equalizer.Plan!.Gains[ChannelId.Game][0]);
        Assert.Equal([new EqApp(7, "a", ChannelId.Game)], equalizer.Plan.Apps);

        engine.Edit(s => SettingsEditor.SetEqOn(s, ChannelId.Game, false));
        Assert.False(MixerViewComparer.Same(before, engine.Reconcile()));
        Assert.Equal(0, equalizer.Plan.Gains[ChannelId.Game][0]);
    }

    [Fact]
    public void Without_an_equalizer_or_an_output_it_is_unavailable()
    {
        using var audio = new FakeAudioSystem();
        Assert.Equal(EqSupport.Unavailable, new MixerEngine(audio, new MixerSettings(), equalizer: new FakeEqualizer()).Reconcile().Channels[0].Eq!.Support);
        audio.AddDevice("a");
        Assert.Equal(EqSupport.Unavailable, new MixerEngine(audio, new MixerSettings()).Reconcile().Channels[0].Eq!.Support);
    }
}
