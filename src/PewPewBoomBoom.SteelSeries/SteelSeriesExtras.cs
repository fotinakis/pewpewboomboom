using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.SteelSeries;

/// <summary>
/// Reports headset power, battery and the balance dial. The dongle stays connected when the headset is off, so Windows
/// can't tell, and the headset doesn't announce changes, so it is asked again and again, at the rate
/// <see cref="DialPace"/> sets.
/// </summary>
public sealed class SteelSeriesExtras(IHeadsetPortFinder finder, DialPace? pace = null) : IDeviceExtras
{
    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(2);

    private readonly DialPace _pace = pace ?? new DialPace();
    private readonly CancellationTokenSource _stop = new();
    private volatile IReadOnlyList<DeviceExtraState> _states = [];
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task? _loop;

    public event Action? Changed;

    public IReadOnlyList<DeviceExtraState> States => _states;

    public IReadOnlyCollection<string> CompanionProcesses { get; } = ["steelseriessonar.exe"];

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
                using var port = finder.Open();
                if (port is null)
                {
                    Publish(null);
                }
                else
                {
                    await PollAsync(port, stop).ConfigureAwait(false);
                }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                // Unplugged, busy or silent. The last known state stands until the next look, because guessing
                // that a silent headset is on would send sound to nobody.
            }

            _ready.TrySetResult();
            try
            {
                await Task.Delay(RetryInterval, stop).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task PollAsync(IHeadsetPort port, CancellationToken stop)
    {
        var request = Nova5Protocol.StatusRequest();
        var buffer = new byte[Nova5Protocol.ReportLength];
        var missed = 0;
        while (true)
        {
            var wait = _pace.Resting;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
                timeout.CancelAfter(ReplyTimeout);
                await port.WriteAsync(request, timeout.Token).ConfigureAwait(false);

                // Other programs' replies arrive here too. Any status reply is good.
                HeadsetStatus? status;
                do
                {
                    var length = await port.ReadAsync(buffer, timeout.Token).ConfigureAwait(false);
                    status = Nova5Protocol.Parse(buffer.AsSpan(0, length));
                }
                while (status is null);

                missed = 0;
                Publish(new DeviceExtraState(port.ContainerId, status.IsPoweredOn, status.Dial, status.BatteryPercent));
                wait = _pace.Next(status.Dial);
            }
            catch (OperationCanceledException) when (!stop.IsCancellationRequested && ++missed < 5)
            {
                // One lost reply says nothing about the headset, so the last known state stands.
                _ready.TrySetResult();
            }

            await Task.Delay(wait, stop).ConfigureAwait(false);
        }
    }

    private void Publish(DeviceExtraState? state)
    {
        IReadOnlyList<DeviceExtraState> next = state is null ? [] : [state];
        if (!_states.SequenceEqual(next))
        {
            _states = next;
            Changed?.Invoke();
        }

        _ready.TrySetResult();
    }
}
