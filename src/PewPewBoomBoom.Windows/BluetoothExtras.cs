using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Windows;

/// <summary>Reports the battery of every Bluetooth device that tells Windows its level, whatever the brand.</summary>
public sealed class BluetoothExtras(IBatterySource source, TimeSpan? readInterval = null) : IDeviceExtras
{
    private readonly TimeSpan _readInterval = readInterval ?? TimeSpan.FromSeconds(10);
    private readonly CancellationTokenSource _stop = new();
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile IReadOnlyList<DeviceExtraState> _states = [];
    private Task? _loop;

    public event Action? Changed;

    public IReadOnlyList<DeviceExtraState> States => _states;

    public IReadOnlyCollection<string> CompanionProcesses { get; } = [];

    public Task Ready => _ready.Task;

    public void Start() => _loop ??= Task.Run(() => RunAsync(_stop.Token));

    public void Dispose()
    {
        if (!_stop.IsCancellationRequested)
        {
            _stop.Cancel();
            _loop?.Wait(TimeSpan.FromSeconds(3));
        }
    }

    private async Task RunAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                Publish(source.Read());
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                // The mixer works without battery levels. The last known ones stand until the next read.
            }

            _ready.TrySetResult();
            try
            {
                await Task.Delay(_readInterval, stop).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private void Publish(IReadOnlyList<BatteryReading> readings)
    {
        // One headset can report through several Bluetooth services. The lowest level is the safe one to show.
        List<DeviceExtraState> next =
        [
            .. readings
                .Where(r => r.Percent is >= 0 and <= 100)
                .GroupBy(r => r.ContainerId)
                .OrderBy(g => g.Key)
                .Select(g => new DeviceExtraState(g.Key, null, null, g.Min(r => r.Percent))),
        ];
        if (!_states.SequenceEqual(next))
        {
            _states = next;
            Changed?.Invoke();
        }
    }
}
