namespace PewPewBoomBoom.Core;

/// <summary>Combines what Windows and the add-ons know about which devices can be heard.</summary>
public static class DeviceAvailability
{
    /// <returns>Ids of devices that are connected and not known to be switched off.</returns>
    public static IReadOnlySet<string> Find(AudioSnapshot snapshot, IReadOnlyCollection<DeviceExtraState> extras)
    {
        var off = extras.Where(e => e.IsPoweredOn == false).Select(e => (Guid?)e.ContainerId).ToHashSet();
        return snapshot.Devices
            .Where(d => d.IsActive && (d.ContainerId is null || !off.Contains(d.ContainerId)))
            .Select(d => d.Id)
            .ToHashSet();
    }

    /// <returns>The dial of a device that is switched on, or null.</returns>
    public static BalanceDial? ActiveDial(IReadOnlyCollection<DeviceExtraState> extras) =>
        extras.FirstOrDefault(e => e.Dial is not null && e.IsPoweredOn != false)?.Dial;
}
