using PewPewBoomBoom.SteelSeries;

namespace PewPewBoomBoom.Tests;

/// <summary>Talks to a real headset when one is plugged in.</summary>
public class HidHeadsetPortFinderTests
{
    [Fact]
    public async Task Real_headset_answers_a_status_request()
    {
        using var port = new HidHeadsetPortFinder().Open();
        if (port is null)
        {
            return; // No supported headset on this PC.
        }

        Assert.NotEqual(Guid.Empty, port.ContainerId);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        await port.WriteAsync(Nova5Protocol.StatusRequest(), timeout.Token);
        var buffer = new byte[Nova5Protocol.ReportLength];
        HeadsetStatus? status;
        do
        {
            status = Nova5Protocol.Parse(buffer.AsSpan(0, await port.ReadAsync(buffer, timeout.Token)));
        }
        while (status is null);

        Assert.InRange(status.BatteryPercent ?? -1, 0, 100);
    }
}
