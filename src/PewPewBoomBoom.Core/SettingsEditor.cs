namespace PewPewBoomBoom.Core;

/// <summary>What the user can change. Each method returns new settings, or the same ones when nothing changed.</summary>
public static class SettingsEditor
{
    public static MixerSettings SetVolume(MixerSettings settings, ChannelId channel, double volume) =>
        settings.With(channel, c => c with { Volume = Math.Clamp(volume, 0, 1) });

    public static MixerSettings SetMuted(MixerSettings settings, ChannelId channel, bool muted) =>
        settings.With(channel, c => c with { Muted = muted });

    public static MixerSettings SetDeviceEnabled(MixerSettings settings, ChannelId channel, string deviceId, bool enabled) =>
        ChangeDevice(settings, channel, deviceId, d => d with { Enabled = enabled });

    /// <summary>Showing a hidden device puts it last and switches it on. Hiding it leaves its place and switch as they are.</summary>
    public static MixerSettings SetDeviceHidden(MixerSettings settings, ChannelId channel, string deviceId, bool hidden)
    {
        var changed = ChangeDevice(settings, channel, deviceId, d => d with { Hidden = hidden, Enabled = d.Enabled || !hidden });
        var isRevealed = !hidden && settings[channel].Devices.Any(d => d.Id == deviceId && d.Hidden);
        return isRevealed ? MoveDevice(changed, channel, deviceId, beforeId: null) : changed;
    }

    public static MixerSettings SetDeviceHiddenEverywhere(MixerSettings settings, string deviceId, bool hidden) =>
        Channels.All.Aggregate(settings, (s, channel) => SetDeviceHidden(s, channel, deviceId, hidden));

    /// <summary>Moves a device in front of another, or to the end when <paramref name="beforeId"/> is null.</summary>
    public static MixerSettings MoveDevice(MixerSettings settings, ChannelId channel, string deviceId, string? beforeId)
    {
        var devices = settings[channel].Devices;
        if (deviceId == beforeId || devices.Find(d => d.Id == deviceId) is not { } entry)
        {
            return settings;
        }

        var others = devices.Remove(entry);
        var index = others.FindIndex(d => d.Id == beforeId);
        return settings.With(channel, c => c with { Devices = others.Insert(index < 0 ? others.Count : index, entry) });
    }

    /// <summary>Sends an app to a channel and keeps it there.</summary>
    public static MixerSettings PinApp(MixerSettings settings, string appKey, string appName, ChannelId channel) =>
        channel.AcceptsPins() ? settings with { Pins = settings.Pins.SetItem(appKey, new PinnedApp(appName, channel)) } : settings;

    public static MixerSettings SetShowAux(MixerSettings settings, bool show) => settings with { ShowAux = show };

    private static MixerSettings ChangeDevice(MixerSettings settings, ChannelId channel, string deviceId, Func<DeviceEntry, DeviceEntry> change)
    {
        var index = settings[channel].Devices.FindIndex(d => d.Id == deviceId);
        return index < 0
            ? settings
            : settings.With(channel, c => c with { Devices = c.Devices.SetItem(index, change(c.Devices[index])) });
    }
}
