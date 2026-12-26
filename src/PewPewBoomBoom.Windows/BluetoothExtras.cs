using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Windows;

/// <summary>Reports the battery of every Bluetooth device that tells Windows its level, whatever the brand.</summary>
public sealed class BluetoothExtras : IDeviceExtras
{
    private readonly IBatteryFeed _feed;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, BatteryReading> _readings = [];
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile IReadOnlyList<DeviceExtraState> _states = [];

    public BluetoothExtras(IBatteryFeed feed)
    {
        _feed = feed;
        feed.Read += OnRead;
        feed.Removed += OnRemoved;
        feed.Listed += () => _ready.TrySetResult();
    }

    public event Action? Changed;

    public IReadOnlyList<DeviceExtraState> States => _states;

    public IReadOnlyCollection<string> CompanionProcesses { get; } = [];

    public Task Ready => _ready.Task;

    public void Start()
    {
        try
        {
            _feed.Start();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // The mixer works without battery levels.
            _ready.TrySetResult();
        }
    }

    public void Dispose() => _feed.Dispose();

    private void OnRead(string id, BatteryReading reading) => Update(() =>
    {
        var known = _readings.GetValueOrDefault(id);
        _readings[id] = new BatteryReading(reading.ContainerId ?? known?.ContainerId, reading.Percent ?? known?.Percent);
    });

    private void OnRemoved(string id) => Update(() => _readings.Remove(id));

    private void Update(Action change)
    {
        lock (_lock)
        {
            change();

            // One headset can report through several Bluetooth services. The lowest level is the safe one to show.
            List<DeviceExtraState> next =
            [
                .. _readings.Values
                    .Where(r => r is { ContainerId: not null, Percent: >= 0 and <= 100 })
                    .GroupBy(r => r.ContainerId!.Value)
                    .OrderBy(g => g.Key)
                    .Select(g => new DeviceExtraState(g.Key, null, null, g.Min(r => r.Percent))),
            ];
            if (_states.SequenceEqual(next))
            {
                return;
            }

            _states = next;
        }

        Changed?.Invoke();
    }
}
