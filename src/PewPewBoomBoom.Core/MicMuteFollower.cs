namespace PewPewBoomBoom.Core;

/// <summary>
/// Accepts a mic mute that was changed outside the mixer, such as with a mute key. Anything else would turn on a mic
/// that the user has just switched off.
/// </summary>
public sealed class MicMuteFollower
{
    private (string? DeviceId, bool Muted)? _last;

    /// <param name="mic">The mic in use, or null when every mic is off.</param>
    /// <returns>Settings with the outside change. The mixer must then apply them, because the next call compares with that.</returns>
    public MixerSettings Follow(MixerSettings settings, AudioDevice? mic)
    {
        // At the start there is nothing to compare with, so a muted mic stays muted.
        // After switching to another mic, the channel's own state applies.
        var changedOutside = mic is not null
            && (_last is not { } last ? mic.IsMuted : last.DeviceId == mic.Id && last.Muted != mic.IsMuted);
        if (changedOutside && settings[ChannelId.Mic].Muted != mic!.IsMuted)
        {
            settings = SettingsEditor.SetMuted(settings, ChannelId.Mic, mic.IsMuted);
        }

        _last = (mic?.Id, settings[ChannelId.Mic].Muted);
        return settings;
    }
}
