using PewPewBoomBoom.SteelSeries;

namespace PewPewBoomBoom.Tests;

/// <summary>Talks to a real headset when one is plugged in.</summary>
public class HidHeadsetPortFinderTests
{
    [Fact]
    [Trait("Category", "Integration")]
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
        HeadsetStatus? status;
        do
        {
            status = Nova5Protocol.Parse(await port.ReadAsync(timeout.Token));
        }
        while (status is null);

        Assert.InRange(status.BatteryPercent ?? -1, 0, 100);
    }

    [Fact]
    public async Task Hid_port_completes_cleanly_on_eof()
    {
        using var port = new HidHeadsetPortFinder.HidPort(new MemoryStream(), new MemoryStream(), Guid.NewGuid());
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await Assert.ThrowsAnyAsync<System.Threading.Channels.ChannelClosedException>(async () => await port.ReadAsync(timeout.Token));
        port.Dispose();
    }

    [Fact]
    public async Task Hid_port_bounds_queued_reports()
    {
        var reports = Enumerable.Range(0, 100).Select(i => new byte[Nova5Protocol.ReportLength]).ToArray();
        for (var i = 0; i < reports.Length; i++)
        {
            reports[i][1] = (byte)i;
        }

        var status = new MemoryStream(reports.SelectMany(r => r).ToArray());
        var announcements = new SlowStream();
        using var port = new HidHeadsetPortFinder.HidPort(status, announcements, Guid.NewGuid());
        await Task.Delay(100);
        var received = new List<byte>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        while (true)
        {
            try
            {
                var report = await port.ReadAsync(timeout.Token);
                received.Add(report[1]);
            }
            catch (System.Threading.Channels.ChannelClosedException)
            {
                break;
            }
        }

        Assert.InRange(received.Count, 1, 64);
        Assert.Equal(99, received[^1]);
    }

    private sealed class SlowStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush() => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
