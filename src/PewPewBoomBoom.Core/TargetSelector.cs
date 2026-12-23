namespace PewPewBoomBoom.Core;

/// <summary>Picks the device each channel uses.</summary>
public static class TargetSelector
{
    /// <returns>The first device that is available, switched on and not hidden. Null means the channel is silent.</returns>
    public static IReadOnlyDictionary<ChannelId, string?> Select(MixerSettings settings, IReadOnlySet<string> availableIds) =>
        Channels.All.ToDictionary(
            id => id,
            id => settings[id].Devices.Find(d => d.Enabled && !d.Hidden && availableIds.Contains(d.Id))?.Id);
}
