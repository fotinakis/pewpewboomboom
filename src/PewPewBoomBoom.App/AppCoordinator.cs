using PewPewBoomBoom.Core.Updates;

namespace PewPewBoomBoom.App;

/// <summary>
/// Owns app-level lifetime resources, shutdown cancellation, startup proof, and update execution independently of WPF.
/// </summary>
public sealed class AppCoordinator : IDisposable
{
    private readonly CancellationTokenSource _closing = new();
    private readonly List<IDisposable> _owned = [];
    private int _disposed;

    public AppCoordinator() => Closing = _closing.Token;

    public CancellationToken Closing { get; }

    public bool IsBroken { get; private set; }

    public bool IsConfirmed { get; private set; }

    public T Own<T>(T resource) where T : IDisposable
    {
        _owned.Add(resource);
        return resource;
    }

    public void MarkBroken() => IsBroken = true;

    public bool ShouldExitOnUnhandledError(bool hasTray, string? startedSignal) =>
        !hasTray || (startedSignal is not null && !IsConfirmed);

    public async Task ProveStartAsync(
        LaunchOptions options,
        bool isInstalled,
        Action<string> confirm,
        Action dropPrevious,
        Action<Exception> log,
        TimeSpan? proofTime = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        try
        {
            if (options.StartedSignal is { } signal)
            {
                confirm(signal);
            }

            IsConfirmed = true;
            if (isInstalled)
            {
                await (delay ?? Task.Delay)(proofTime ?? SetupRunner.ProofTime, _closing.Token).ConfigureAwait(false);
                if (!IsBroken)
                {
                    await Task.Run(dropPrevious).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
            // Closing during startup confirmation.
        }
        catch (Exception exception)
        {
            log(exception);
        }
    }

    public async Task RunUpdateActionAsync(Func<CancellationToken, Task<bool>> action, Action requestShutdown, Action<Exception> log)
    {
        try
        {
            if (await action(_closing.Token).ConfigureAwait(false))
            {
                requestShutdown();
            }
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
            // Closing while updating.
        }
        catch (Exception exception)
        {
            log(exception);
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _closing.Cancel();
        for (var i = _owned.Count - 1; i >= 0; i--)
        {
            _owned[i].Dispose();
        }

        _owned.Clear();
        _closing.Dispose();
    }
}
