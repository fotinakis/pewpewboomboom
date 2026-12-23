using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Tests;

public class MicMuteFollowerTests
{
    private readonly MicMuteFollower _follower = new();
    private MixerSettings _settings = new();

    private bool Follow(string? mic, bool muted)
    {
        _settings = _follower.Follow(_settings, mic is null ? null : Build.Device(mic, DeviceFlow.Capture) with { IsMuted = muted });
        return _settings[ChannelId.Mic].Muted;
    }

    private void Mute(bool muted) => _settings = SettingsEditor.SetMuted(_settings, ChannelId.Mic, muted);

    [Fact]
    public void An_outside_mute_and_unmute_are_accepted()
    {
        Assert.False(Follow("m", false));
        Assert.True(Follow("m", true));
        Assert.True(Follow("m", true));
        Assert.False(Follow("m", false));
    }

    [Fact]
    public void The_mixers_own_button_wins_over_the_state_it_is_about_to_change()
    {
        Follow("m", false);
        Mute(true);
        Assert.True(Follow("m", false));
        Assert.True(Follow("m", true));
        Mute(false);
        Assert.False(Follow("m", true));
    }

    [Fact]
    public void A_mic_that_is_muted_at_the_start_stays_muted() => Assert.True(Follow("m", true));

    [Fact]
    public void An_unmuted_mic_at_the_start_does_not_undo_a_saved_mute()
    {
        Mute(true);
        Assert.True(Follow("m", false));
    }

    [Fact]
    public void Switching_mics_keeps_the_channels_state()
    {
        Follow("m", false);
        Assert.False(Follow("w", true));
        Assert.False(Follow(null, false));
        Assert.False(Follow("m", true));
    }
}
