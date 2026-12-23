namespace PewPewBoomBoom.SteelSeries;

/// <summary>An open connection to a headset's dongle.</summary>
public interface IHeadsetPort : IDisposable
{
    Guid ContainerId { get; }

    Task WriteAsync(ReadOnlyMemory<byte> report, CancellationToken cancellation);

    ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellation);
}

public interface IHeadsetPortFinder
{
    /// <returns>Null when no supported dongle is plugged in.</returns>
    IHeadsetPort? Open();
}
