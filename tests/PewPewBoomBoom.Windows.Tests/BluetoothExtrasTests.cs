using PewPewBoomBoom.Core;
using PewPewBoomBoom.Windows;

namespace PewPewBoomBoom.Tests;

public sealed class BluetoothExtrasTests : IDisposable
{
    private static readonly Guid Headset = Guid.NewGuid();
    private readonly FakeSource _source = new();
    private readonly BluetoothExtras _extras;
    private readonly SemaphoreSlim _changed = new(0);

    public BluetoothExtrasTests()
    {
        _extras = new BluetoothExtras(_source, TimeSpan.FromMilliseconds(5));
        _extras.Changed += () => _changed.Release();
    }

    public void Dispose()
    {
        _extras.Dispose();
        _changed.Dispose();
    }

    [Fact]
    public async Task Follows_a_battery()
    {
        await StartAsync(new BatteryReading(Headset, 80));
        Assert.Equal([new DeviceExtraState(Headset, null, null, 80)], _extras.States);

        await ChangeAsync(new BatteryReading(Headset, 70));
        Assert.Equal([new DeviceExtraState(Headset, null, null, 70)], _extras.States);

        await ChangeAsync();
        Assert.Empty(_extras.States);
    }

    [Fact]
    public async Task The_same_level_is_announced_once()
    {
        await StartAsync(new BatteryReading(Headset, 80));
        await _source.ReadAgainAsync();
        Assert.Equal(1, _changed.CurrentCount);
    }

    [Fact]
    public async Task A_headset_with_several_services_shows_its_lowest_level()
    {
        await StartAsync(new BatteryReading(Headset, 80), new BatteryReading(Headset, 75));
        Assert.Equal(75, Assert.Single(_extras.States).BatteryPercent);
    }

    [Fact]
    public async Task Leaves_out_impossible_levels()
    {
        await StartAsync(new BatteryReading(Headset, 101));
        Assert.Empty(_extras.States);
    }

    [Fact]
    public async Task A_failed_read_keeps_the_last_level()
    {
        await StartAsync(new BatteryReading(Headset, 80));
        _source.Error = new InvalidOperationException();
        await _source.ReadAgainAsync();
        Assert.Equal(80, Assert.Single(_extras.States).BatteryPercent);
    }

    [Fact]
    public async Task Works_without_battery_levels()
    {
        _source.Error = new EntryPointNotFoundException();
        await StartAsync();
        Assert.Empty(_extras.States);
    }

    private Task StartAsync(params BatteryReading[] readings)
    {
        _source.Readings = readings;
        _extras.Start();
        return _extras.Ready.WaitAsync(TimeSpan.FromSeconds(8));
    }

    private async Task ChangeAsync(params BatteryReading[] readings)
    {
        while (_changed.Wait(0))
        {
        }

        _source.Readings = readings;
        Assert.True(await _changed.WaitAsync(TimeSpan.FromSeconds(8)));
    }

    private sealed class FakeSource : IBatterySource
    {
        private volatile IReadOnlyList<BatteryReading> _readings = [];
        private volatile Exception? _error;
        private int _reads;

        public IReadOnlyList<BatteryReading> Readings
        {
            set => _readings = value;
        }

        public Exception? Error
        {
            set => _error = value;
        }

        public IReadOnlyList<BatteryReading> Read()
        {
            Interlocked.Increment(ref _reads);
            return _error is { } error ? throw error : _readings;
        }

        /// <summary>The second new read starts after the first one was handled.</summary>
        public async Task ReadAgainAsync()
        {
            var wanted = Volatile.Read(ref _reads) + 2;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            while (Volatile.Read(ref _reads) < wanted)
            {
                await Task.Delay(1, timeout.Token);
            }
        }
    }
}
