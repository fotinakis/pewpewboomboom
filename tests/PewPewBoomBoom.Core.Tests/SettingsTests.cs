using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Tests;

public class SettingsTests
{
    [Fact]
    public void Unpinned_and_unknown_apps_play_through_master()
    {
        Assert.Equal(ChannelId.Master, new MixerSettings().ChannelFor("a.exe"));
        Assert.Equal(ChannelId.Master, new MixerSettings().ChannelFor(null));
    }

    [Fact]
    public void Aux_pins_wait_on_master_while_aux_is_not_shown()
    {
        var settings = SettingsEditor.PinApp(new MixerSettings(), "a.exe", "A", ChannelId.Aux);
        Assert.Equal(ChannelId.Aux, settings.ChannelFor("a.exe"));
        settings = SettingsEditor.SetShowAux(settings, false);
        Assert.Equal(ChannelId.Master, settings.ChannelFor("a.exe"));
        Assert.Equal(ChannelId.Aux, SettingsEditor.SetShowAux(settings, true).ChannelFor("a.exe"));
    }

    [Fact]
    public void Only_mic_records()
    {
        Assert.Equal([ChannelId.Mic], Channels.All.Where(c => c.Flow() == DeviceFlow.Capture));
    }

    [Fact]
    public void Unchanged_channel_returns_the_same_settings()
    {
        var settings = new MixerSettings();
        Assert.Same(settings, settings.With(ChannelId.Game, c => c));
    }
}
