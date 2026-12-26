using System.Diagnostics;
using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.SteelSeries;

/// <summary>
/// Reports headset power, battery and the balance dial. The dongle stays connected when the headset is off, so Windows
/// can't tell. The headset announces its changes. It is asked for its whole status only at the start and then rarely, in
/// case an announcement was missed, because status requests may cause crackle.
/// </summary>
/// <param name="finder">Finds the headset's dongle.</param>
/// <param name="checkInterval">How long after a status reply to ask again.</param>
/// <param name="replyTimeout">How long the dongle has to take a request, and then to answer it.</param>
/// <param name="retryInterval">How long to wait before opening the dongle again.</param>
public sealed class SteelSeriesExtras(IHeadsetPortFinder finder, TimeSpan? checkInterval = null, TimeSpan? replyTimeout = null, TimeSpan? retryInterval = null) : IDeviceExtras
{
    private const int MissedRepliesBeforeReopening = 5;

    private readonly TimeSpan _replyTimeout = replyTimeout ?? TimeSpan.FromSeconds(1);
    private readonly TimeSpan _retryInterval = retryInterval ?? TimeSpan.FromSeconds(2);
    private readonly TimeSpan _checkInterval = checkInterval ?? TimeSpan.FromMinutes(1);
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
                    await FollowAsync(port, stop).ConfigureAwait(false);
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
                await Task.Delay(_retryInterval, stop).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task FollowAsync(IHeadsetPort port, CancellationToken stop)
    {
        HeadsetStatus? status = null;
        var missed = 0;
        while (missed < MissedRepliesBeforeReopening)
        {
            await AskAsync(port, stop).ConfigureAwait(false);
            var answered = false;
            var since = Stopwatch.StartNew();
            var wait = _replyTimeout;
            while (await NextAsync(port, wait - since.Elapsed, stop).ConfigureAwait(false) is { } report)
            {
                // Other programs' replies arrive here too. Any status reply is good.
                if (Nova5Protocol.Parse(report) is { } reply)
                {
                    status = reply;
                    answered = true;
                    since.Restart();
                    wait = _checkInterval;
                }
                else if (status is not null && Nova5Protocol.Apply(status, report) is { } announced)
                {
                    status = announced;
                }
                else
                {
                    continue;
                }

                Publish(new DeviceExtraState(port.ContainerId, status.IsPoweredOn, status.Dial, status.BatteryPercent));
            }

            // One lost reply says nothing about the headset, so the last known state stands.
            _ready.TrySetResult();
            missed = answered ? 0 : missed + 1;
        }
    }

    /// <exception cref="OperationCanceledException">The dongle doesn't take the request, so it needs to be opened again.</exception>
    private async Task AskAsync(IHeadsetPort port, CancellationToken stop)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
        timeout.CancelAfter(_replyTimeout);
        await port.WriteAsync(Nova5Protocol.StatusRequest(), timeout.Token).ConfigureAwait(false);
    }

    /// <returns>Null when nothing arrives in time.</returns>
    private static async Task<byte[]?> NextAsync(IHeadsetPort port, TimeSpan wait, CancellationToken stop)
    {
        if (wait <= TimeSpan.Zero)
        {
            return null;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
        timeout.CancelAfter(wait);
        try
        {
            return await port.ReadAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested)
        {
            return null;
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
