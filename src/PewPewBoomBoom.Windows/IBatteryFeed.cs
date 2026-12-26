namespace PewPewBoomBoom.Windows;

/// <summary>Announces battery levels as Windows learns them. The events come from any thread.</summary>
public interface IBatteryFeed : IDisposable
{
    /// <summary>A new or changed part of a device, by its id.</summary>
    event Action<string, BatteryReading>? Read;

    event Action<string>? Removed;

    /// <summary>Everything Windows already knew has been announced.</summary>
    event Action? Listed;

    void Start();
}

/// <summary>What was announced. A null value is unchanged since the last reading of the same id.</summary>
/// <param name="ContainerId">Matches <see cref="Core.AudioDevice.ContainerId"/>.</param>
public sealed record BatteryReading(Guid? ContainerId, int? Percent);
