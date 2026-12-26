namespace PewPewBoomBoom.Windows;

/// <summary>Reads the battery levels that Windows knows.</summary>
public interface IBatterySource
{
    IReadOnlyList<BatteryReading> Read();
}

/// <param name="ContainerId">Matches <see cref="Core.AudioDevice.ContainerId"/>.</param>
public sealed record BatteryReading(Guid ContainerId, int Percent);
