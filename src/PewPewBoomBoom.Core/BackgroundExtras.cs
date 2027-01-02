namespace PewPewBoomBoom.Core;

/// <summary>An add-on that looks at its devices on a background task, again and again. A failed look never stops it.</summary>
/// <param name="interval">How long to wait between looks.</param>
public abstract class BackgroundExtras(TimeSpan interval) : IDeviceExtras
{
    private readonly CancellationTokenSource _stop = new();
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile IReadOnlyList<DeviceExtraState> _states = [];
    private Task? _loop;
    private int _disposed;

    public event Action? Changed;

    public IReadOnlyList<DeviceExtraState> States => _states;

    public virtual IReadOnlyCollection<string> CompanionProcesses => [];

    public Task Ready => _ready.Task;

    public void Start() => _loop ??= Task.Run(() => RunAsync(_stop.Token));

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _stop.Cancel();
            _loop?.Wait(TimeSpan.FromSeconds(3));
            if (_loop is null or { IsCompleted: true })
            {
                _stop.Dispose();
            }
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Takes one look and publishes what it finds. It may go on for as long as there is something to follow. When it
    /// throws, the last known states stand until the next look.
    /// </summary>
    protected abstract Task LookAsync(CancellationToken cancel);

    protected void Publish(IReadOnlyList<DeviceExtraState> states)
    {
        if (!_states.SequenceEqual(states))
        {
            _states = states;
            Changed?.Invoke();
        }

        StopWaiting();
    }

    /// <summary>Lets the mixer start without an answer.</summary>
    protected void StopWaiting() => _ready.TrySetResult();

    private async Task RunAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                await LookAsync(stop).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                // The mixer works without add-ons.
            }

            StopWaiting();
            await Task.Delay(interval, stop).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }
}
