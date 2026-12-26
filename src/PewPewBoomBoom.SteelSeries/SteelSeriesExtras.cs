using System.Diagnostics;
using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.SteelSeries;

/// <summary>
/// Reports headset power, battery and the balance dial. The dongle stays connected when the headset is off, so Windows
/// can't tell. The headset announces its changes. It is also asked for its whole status, at first and then as often as
/// <see cref="StatusPace"/> says.
/// </summary>
public sealed class SteelSeriesExtras(IHeadsetPortFinder finder, Func<StatusPace>? createPace = null) : IDeviceExtras
{
    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(2);
    private const int MissedRepliesBeforeReopening = 5;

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
                await Task.Delay(RetryInterval, stop).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task FollowAsync(IHeadsetPort port, CancellationToken stop)
    {
        // What one connection announced says nothing about the next.
        var pace = createPace?.Invoke() ?? new StatusPace();
        HeadsetStatus? status = null;
        var missed = 0;
        while (true)
        {
            await AskAsync(port, stop).ConfigureAwait(false);
            var answered = false;
            var since = Stopwatch.StartNew();
            var wait = ReplyTimeout;
            while (await NextAsync(port, wait - since.Elapsed, stop).ConfigureAwait(false) is { } report)
            {
                // Other programs' replies arrive here too. Any status reply is good.
                if (Nova5Protocol.Parse(report) is { } reply)
                {
                    pace.Answered(isNews: status is not null && reply != status);
                    status = reply;
                    answered = true;
                    missed = 0;
                }
                else if (status is not null && Nova5Protocol.Apply(status, report) is { } announced)
                {
                    pace.Announced();
                    status = announced;
                }
                else
                {
                    continue;
                }

                Publish(new DeviceExtraState(port.ContainerId, status.IsPoweredOn, status.Dial, status.BatteryPercent));
                if (answered)
                {
                    since.Restart();
                    wait = pace.Wait;
                }
            }

            if (!answered)
            {
                // One lost reply says nothing about the headset, so the last known state stands.
                _ready.TrySetResult();
                if (++missed == MissedRepliesBeforeReopening)
                {
                    return;
                }

                await Task.Delay(pace.Asking, stop).ConfigureAwait(false);
            }
        }
    }

    /// <exception cref="OperationCanceledException">The dongle doesn't take the request, so it needs to be opened again.</exception>
    private static async Task AskAsync(IHeadsetPort port, CancellationToken stop)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
        timeout.CancelAfter(ReplyTimeout);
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
