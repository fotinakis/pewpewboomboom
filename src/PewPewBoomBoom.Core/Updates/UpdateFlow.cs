using System.Diagnostics.CodeAnalysis;

namespace PewPewBoomBoom.Core.Updates;

/// <summary>Finds, downloads and installs releases. Implementations only offer releases they can trust.</summary>
public interface IUpdater
{
    /// <returns>Whether a newer version can be downloaded.</returns>
    Task<bool> CheckAsync(CancellationToken cancel);

    /// <summary>Downloads and verifies the version that the last check found.</summary>
    Task DownloadAsync(Action<int> progress, CancellationToken cancel);

    /// <summary>Swaps versions and starts the app again once this process has ended.</summary>
    void InstallAfterExit();
}

public enum UpdateStage
{
    None,
    Available,
    Downloading,
    Failed,
}

/// <param name="Progress">0 to 100 while downloading.</param>
public sealed record UpdateStatus(UpdateStage Stage, int Progress = 0)
{
    public static readonly UpdateStatus None = new(UpdateStage.None);
}

/// <summary>Decides when to look for updates. It only downloads and installs one when asked.</summary>
[SuppressMessage("Design", "CA1001", Justification = "The semaphore holds nothing to release unless its wait handle is used.")]
public sealed class UpdateFlow(IUpdater updater, Action<Exception> failed)
{
    public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(6);

    private readonly Lock _lock = new();
    private readonly SemaphoreSlim _updater = new(1);

    /// <summary>May be raised on any thread.</summary>
    public event Action<UpdateStatus>? Changed;

    public UpdateStatus Status { get; private set; } = UpdateStatus.None;

    /// <summary>Checks now and then at every interval until canceled.</summary>
    public async Task RunAsync(Func<TimeSpan, CancellationToken, Task> wait, CancellationToken cancel)
    {
        try
        {
            while (true)
            {
                await CheckAsync(cancel).ConfigureAwait(false);
                await wait(CheckInterval, cancel).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            // The app is closing.
        }
    }

    /// <summary>A failed check is reported and leaves an update that was already found on offer.</summary>
    public async Task CheckAsync(CancellationToken cancel)
    {
        await _updater.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            if (await updater.CheckAsync(cancel).ConfigureAwait(false))
            {
                lock (_lock)
                {
                    if (Status.Stage != UpdateStage.None)
                    {
                        return;
                    }
                }

                Set(new UpdateStatus(UpdateStage.Available));
            }
        }
        catch (Exception exception) when (!cancel.IsCancellationRequested)
        {
            failed(exception);
        }
        finally
        {
            _updater.Release();
        }
    }

    /// <returns>True when the app should close so that the update can be installed.</returns>
    public async Task<bool> InstallAsync(CancellationToken cancel)
    {
        lock (_lock)
        {
            if (Status.Stage is not (UpdateStage.Available or UpdateStage.Failed))
            {
                return false;
            }

            Status = new UpdateStatus(UpdateStage.Downloading);
        }

        Changed?.Invoke(Status);
        await _updater.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            await updater.DownloadAsync(progress => Set(new UpdateStatus(UpdateStage.Downloading, progress)), cancel).ConfigureAwait(false);
            updater.InstallAfterExit();
            return true;
        }
        catch (Exception exception) when (!cancel.IsCancellationRequested)
        {
            failed(exception);
            Set(new UpdateStatus(UpdateStage.Failed));
            return false;
        }
        finally
        {
            _updater.Release();
        }
    }

    private void Set(UpdateStatus status)
    {
        lock (_lock)
        {
            Status = status;
        }

        Changed?.Invoke(status);
    }
}
