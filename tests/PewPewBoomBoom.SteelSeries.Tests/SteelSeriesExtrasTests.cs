using System.Threading.Channels;
using PewPewBoomBoom.Core;
using PewPewBoomBoom.SteelSeries;

namespace PewPewBoomBoom.Tests;

public sealed class SteelSeriesExtrasTests : IDisposable
{
    private readonly FakePort _port = new();
    private readonly SteelSeriesExtras _extras;
    private readonly SemaphoreSlim _changed = new(0);

    public SteelSeriesExtrasTests()
    {
        _extras = new SteelSeriesExtras(_port, TimeSpan.FromMilliseconds(5));
        _extras.Changed += () => _changed.Release();
    }

    private async Task<DeviceExtraState?> NextAsync()
    {
        Assert.True(await _changed.WaitAsync(TimeSpan.FromSeconds(8)));
        return _extras.States.SingleOrDefault();
    }

    [Fact]
    public async Task Reports_power_and_dial_changes_only()
    {
        _port.Reply = "00B003025F036464";
        _extras.Start();
        Assert.Equal(new DeviceExtraState(_port.ContainerId, true, new BalanceDial(1, 1)), await NextAsync());
        await Task.Delay(100);
        Assert.Equal(0, _changed.CurrentCount);

        _port.Reply = "00B003025F036432";
        Assert.Equal(new BalanceDial(1, 0.5), (await NextAsync())!.Dial);
        _port.Reply = "00B002025F036432";
        Assert.False((await NextAsync())!.IsPoweredOn);
    }

    [Fact]
    public async Task Unplugging_clears_the_state_and_replugging_brings_it_back()
    {
        _port.Reply = "00B003025F036464";
        _extras.Start();
        await NextAsync();
        _port.IsPlugged = false;
        Assert.Null(await NextAsync());
        _port.IsPlugged = true;
        Assert.True((await NextAsync())!.IsPoweredOn);
    }

    [Fact]
    public async Task Skips_other_reports_and_keeps_the_state_through_a_lost_reply()
    {
        _port.Prefix = "00B103025F036464";
        _port.Reply = "00B002025F036464";
        _extras.Start();
        Assert.False((await NextAsync())!.IsPoweredOn);
        _port.Reply = null;
        await Task.Delay(1500);
        Assert.False(Assert.Single(_extras.States).IsPoweredOn);
    }

    [Fact]
    public void Leaves_Sonar_alone() => Assert.Contains("steelseriessonar.exe", _extras.CompanionProcesses);

    public void Dispose() => _extras.Dispose();

    private sealed class FakePort : IHeadsetPort, IHeadsetPortFinder
    {
        private readonly Channel<byte[]> _replies = Channel.CreateUnbounded<byte[]>();

        public Guid ContainerId { get; } = Guid.NewGuid();

        public volatile string? Reply;

        public volatile string? Prefix;

        public volatile bool IsPlugged = true;

        public IHeadsetPort? Open() => IsPlugged ? this : null;

        public Task WriteAsync(ReadOnlyMemory<byte> report, CancellationToken cancellation)
        {
            if (!IsPlugged)
            {
                throw new IOException("Unplugged.");
            }

            foreach (var reply in new[] { Prefix, Reply }.OfType<string>())
            {
                _replies.Writer.TryWrite(Convert.FromHexString(reply));
            }

            return Task.CompletedTask;
        }

        public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellation)
        {
            var reply = await _replies.Reader.ReadAsync(cancellation);
            reply.CopyTo(buffer);
            return reply.Length;
        }

        public void Dispose()
        {
        }
    }
}
