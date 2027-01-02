namespace PewPewBoomBoom.SteelSeries;

/// <summary>An open connection to a headset's dongle.</summary>
public interface IHeadsetPort : IDisposable
{
    Guid ContainerId { get; }

    IHeadsetProtocol Protocol => Nova5Protocol.Instance;

    Task WriteAsync(ReadOnlyMemory<byte> report, CancellationToken cancellation);

    /// <returns>The next report, whether a reply or an announcement. Canceling loses none.</returns>
    ValueTask<byte[]> ReadAsync(CancellationToken cancellation);
}

public interface IHeadsetPortFinder
{
    /// <returns>Null when no supported dongle is plugged in.</returns>
    IHeadsetPort? Open();
}
