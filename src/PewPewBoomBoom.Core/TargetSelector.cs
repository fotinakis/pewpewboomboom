namespace PewPewBoomBoom.Core;

/// <summary>Picks the device each channel uses.</summary>
public static class TargetSelector
{
    /// <returns>The first device that is enabled and available. Null means the channel is silent.</returns>
    public static IReadOnlyDictionary<ChannelId, string?> Select(MixerSettings settings, IReadOnlySet<string> availableIds) =>
        Channels.All.ToDictionary(
            id => id,
            id => settings[id].Devices.Find(d => d.Enabled && availableIds.Contains(d.Id))?.Id);
}
