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
    public async Task Reports_power_battery_and_dial_changes_only()
    {
        _port.Reply = "00B003025F036464";
        _extras.Start();
        Assert.Equal(new DeviceExtraState(_port.ContainerId, true, new BalanceDial(1, 1), 95), await NextAsync());
        await Task.Delay(100);
        Assert.Equal(0, _changed.CurrentCount);

        _port.Reply = "00B003025F036432";
        Assert.Equal(new BalanceDial(1, 0.5), (await NextAsync())!.Dial);
        _port.Reply = "00B003025E036432";
        Assert.Equal(94, (await NextAsync())!.BatteryPercent);
        _port.Reply = "00B002025E036432";
        Assert.False((await NextAsync())!.IsPoweredOn);
    }

    [Fact]
    public async Task Follows_announcements_and_asks_only_once()
    {
        using var extras = new SteelSeriesExtras(_port);
        extras.Changed += () => _changed.Release();
        async Task<DeviceExtraState> Announced(string report)
        {
            _port.Announce(report);
            Assert.True(await _changed.WaitAsync(TimeSpan.FromSeconds(8)));
            return extras.States.Single();
        }

        _port.Reply = "00B003025F036464";
        extras.Start();
        Assert.True(await _changed.WaitAsync(TimeSpan.FromSeconds(8)));
        Assert.Equal(new DeviceExtraState(_port.ContainerId, true, new BalanceDial(1, 0.5), 95), await Announced("00456432"));
        Assert.Equal(94, (await Announced("00B75E02")).BatteryPercent);
        Assert.Equal(new DeviceExtraState(_port.ContainerId, false, new BalanceDial(1, 0.5), 94), await Announced("00B90202"));
        Assert.True((await Announced("00B90302")).IsPoweredOn);
        await Task.Delay(1200);
        Assert.Equal(1, _port.Requests);
        Assert.Equal(0, _changed.CurrentCount);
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
    public async Task An_off_headset_stays_off_while_the_dongle_is_silent()
    {
        _port.Reply = "00B002025F036464";
        _extras.Start();
        await NextAsync();
        Assert.True(_extras.Ready.IsCompleted);
        _port.Reply = null;
        await Task.Delay(6000);
        Assert.False(Assert.Single(_extras.States).IsPoweredOn);
    }

    [Fact]
    public async Task Is_ready_without_a_dongle_or_an_answer()
    {
        _port.IsPlugged = false;
        _extras.Start();
        await _extras.Ready.WaitAsync(TimeSpan.FromSeconds(1));
        using var silent = new SteelSeriesExtras(new FakePort());
        silent.Start();
        Assert.False(silent.Ready.IsCompleted);
        await silent.Ready.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Empty(silent.States);
    }

    [Fact]
    public async Task Keeps_looking_after_an_unexpected_error()
    {
        _port.OpenError = new InvalidOperationException("Unexpected.");
        _port.Reply = "00B003025F036464";
        _extras.Start();
        await _extras.Ready.WaitAsync(TimeSpan.FromSeconds(1));
        _port.OpenError = null;
        Assert.True((await NextAsync())!.IsPoweredOn);
    }

    [Fact]
    public void Leaves_Sonar_alone() => Assert.Contains("steelseriessonar.exe", _extras.CompanionProcesses);

    public void Dispose() => _extras.Dispose();

    private sealed class FakePort : IHeadsetPort, IHeadsetPortFinder
    {
        private readonly Channel<byte[]> _replies = Channel.CreateUnbounded<byte[]>();

        private int _requests;

        public int Requests => _requests;

        public Guid ContainerId { get; } = Guid.NewGuid();

        public volatile string? Reply;

        public volatile string? Prefix;

        public volatile bool IsPlugged = true;

        public volatile Exception? OpenError;

        public IHeadsetPort? Open() => OpenError is { } error ? throw error : IsPlugged ? this : null;

        public void Announce(string report) => _replies.Writer.TryWrite(Convert.FromHexString(report));

        public Task WriteAsync(ReadOnlyMemory<byte> report, CancellationToken cancellation)
        {
            if (!IsPlugged)
            {
                throw new IOException("Unplugged.");
            }

            Interlocked.Increment(ref _requests);
            foreach (var reply in new[] { Prefix, Reply }.OfType<string>())
            {
                _replies.Writer.TryWrite(Convert.FromHexString(reply));
            }

            return Task.CompletedTask;
        }

        public ValueTask<byte[]> ReadAsync(CancellationToken cancellation) => _replies.Reader.ReadAsync(cancellation);

        public void Dispose()
        {
        }
    }
}
