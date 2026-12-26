namespace PewPewBoomBoom.Core;

/// <summary>
/// Optional knowledge about a device that Windows doesn't have. The mixer works without any of these.
/// Each vendor integration is one implementation.
/// </summary>
public interface IDeviceExtras : IDisposable
{
    /// <summary>Raised from any thread when <see cref="States"/> changes.</summary>
    event Action? Changed;

    IReadOnlyList<DeviceExtraState> States { get; }

    /// <summary>
    /// Executable names of the vendor's own audio engine. They play into devices on behalf of other apps,
    /// so the mixer leaves them alone.
    /// </summary>
    IReadOnlyCollection<string> CompanionProcesses { get; }

    /// <summary>
    /// Completes when <see cref="States"/> holds the first answer, or when there is nothing to wait for.
    /// </summary>
    Task Ready { get; }

    void Start();
}

/// <param name="ContainerId">Matches <see cref="AudioDevice.ContainerId"/>.</param>
/// <param name="IsPoweredOn">Null when not known, in which case Windows' own state is used.</param>
/// <param name="Dial">Null when the device has no balance dial.</param>
/// <param name="BatteryPercent">0 to 100, or null when not known.</param>
public sealed record DeviceExtraState(Guid ContainerId, bool? IsPoweredOn, BalanceDial? Dial, int? BatteryPercent = null);

/// <summary>A game and chat balance dial. Both levels are 0 to 1.</summary>
public sealed record BalanceDial(double Game, double Chat)
{
    public static BalanceDial Centered { get; } = new(1, 1);
}
