namespace PewPewBoomBoom.Core;

/// <summary>What the user can change. Each method returns new settings, or the same ones when nothing changed.</summary>
public static class SettingsEditor
{
    public static MixerSettings SetVolume(MixerSettings settings, ChannelId channel, double volume) =>
        settings.With(channel, c => c with { Volume = Math.Clamp(volume, 0, 1) });

    public static MixerSettings SetMuted(MixerSettings settings, ChannelId channel, bool muted) =>
        settings.With(channel, c => c with { Muted = muted });

    /// <summary>A device that is enabled or disabled goes last.</summary>
    public static MixerSettings SetDeviceEnabled(MixerSettings settings, ChannelId channel, string deviceId, bool enabled) =>
        settings[channel].Devices.Find(d => d.Id == deviceId) is { } entry && entry.Enabled != enabled
            ? settings.With(channel, c => c with { Devices = c.Devices.Remove(entry).Add(entry with { Enabled = enabled }) })
            : settings;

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
}
