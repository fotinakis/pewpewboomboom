using PewPewBoomBoom.Core;
using PewPewBoomBoom.Windows;

namespace PewPewBoomBoom.Tests;

public sealed class BluetoothExtrasTests
{
    private static readonly Guid Headset = Guid.NewGuid();
    private readonly FakeFeed _feed = new();
    private readonly BluetoothExtras _extras;
    private int _changes;

    public BluetoothExtrasTests()
    {
        _extras = new BluetoothExtras(_feed);
        _extras.Changed += () => _changes++;
    }

    [Fact]
    public void Follows_a_battery_through_partial_updates()
    {
        _feed.Tell("a", Headset, 80);
        Assert.Equal([new DeviceExtraState(Headset, null, null, 80)], _extras.States);
        _feed.Tell("a", null, 70);
        Assert.Equal([new DeviceExtraState(Headset, null, null, 70)], _extras.States);
        _feed.Tell("a", Headset, null);
        Assert.Equal(2, _changes);

        _feed.Forget("a");
        Assert.Empty(_extras.States);
        Assert.Equal(3, _changes);
    }

    [Fact]
    public void A_headset_with_several_services_shows_its_lowest_level()
    {
        _feed.Tell("a", Headset, 80);
        _feed.Tell("b", Headset, 75);
        Assert.Equal(75, Assert.Single(_extras.States).BatteryPercent);
    }

    [Fact]
    public void Leaves_out_impossible_and_incomplete_readings()
    {
        _feed.Tell("a", Headset, 101);
        _feed.Tell("b", null, 50);
        _feed.Tell("c", Guid.NewGuid(), null);
        Assert.Empty(_extras.States);
        Assert.Equal(0, _changes);
    }

    [Fact]
    public void Is_ready_once_everything_is_listed()
    {
        _extras.Start();
        Assert.False(_extras.Ready.IsCompleted);
        _feed.FinishList();
        Assert.True(_extras.Ready.IsCompleted);
    }

    [Fact]
    public void Works_without_a_feed()
    {
        _feed.StartError = new EntryPointNotFoundException();
        _extras.Start();
        Assert.True(_extras.Ready.IsCompleted);
        _extras.Dispose();
        Assert.True(_feed.IsDisposed);
    }

    private sealed class FakeFeed : IBatteryFeed
    {
        public event Action<string, BatteryReading>? Read;

        public event Action<string>? Removed;

        public event Action? Listed;

        public Exception? StartError { get; set; }

        public bool IsDisposed { get; private set; }

        public void Tell(string id, Guid? container, int? percent) => Read?.Invoke(id, new BatteryReading(container, percent));

        public void Forget(string id) => Removed?.Invoke(id);

        public void FinishList() => Listed?.Invoke();

        public void Start()
        {
            if (StartError is not null)
            {
                throw StartError;
            }
        }

        public void Dispose() => IsDisposed = true;
    }
}
