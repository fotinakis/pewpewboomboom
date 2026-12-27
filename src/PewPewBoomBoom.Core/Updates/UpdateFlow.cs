using System.Diagnostics.CodeAnalysis;

namespace PewPewBoomBoom.Core.Updates;

/// <summary>Finds, downloads and installs releases. Implementations only offer releases they can trust.</summary>
public interface IUpdater
{
    /// <returns>Whether a newer version can be downloaded.</returns>
    Task<bool> CheckAsync(CancellationToken cancel);

    /// <summary>Downloads and verifies the version that the last check found.</summary>
    Task DownloadAsync(Action<int> progress, CancellationToken cancel);

    /// <summary>
    /// Starts the new version's installer. Returns once it is ready and waits for this process to end. Until then nothing
    /// about the installed version has changed.
    /// </summary>
    Task HandOverAsync(CancellationToken cancel);
}

public enum UpdateStage
{
    None,
    Checking,
    UpToDate,
    CheckFailed,
    Available,
    Downloading,
    Failed,
}

/// <param name="Progress">0 to 100 while downloading.</param>
public sealed record UpdateStatus(UpdateStage Stage, int Progress = 0)
{
    public static readonly UpdateStatus None = new(UpdateStage.None);

    /// <summary>Whether there is an update to install.</summary>
    public bool HasUpdate => Stage is UpdateStage.Available or UpdateStage.Downloading or UpdateStage.Failed;
}

/// <summary>Decides when to look for updates. It only downloads and installs one when asked.</summary>
/// <param name="lastFailed">Whether the app is back because the last update didn't work.</param>
[SuppressMessage("Design", "CA1001", Justification = "The semaphore holds nothing to release unless its wait handle is used.")]
public sealed class UpdateFlow(IUpdater updater, Action<Exception> failed, bool lastFailed = false)
{
    public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(6);

    /// <summary>How long the answer to a check stays on screen.</summary>
    public static readonly TimeSpan AnswerTime = TimeSpan.FromSeconds(6);

    private readonly Lock _lock = new();
    private readonly SemaphoreSlim _updater = new(1);

    /// <summary>May be raised on any thread.</summary>
    public event Action<UpdateStatus>? Changed;

    public UpdateStatus Status { get; private set; } = lastFailed ? new(UpdateStage.Failed) : UpdateStatus.None;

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
    /// <returns>Whether the check worked.</returns>
    public async Task<bool> CheckAsync(CancellationToken cancel)
    {
        await _updater.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            if (await updater.CheckAsync(cancel).ConfigureAwait(false))
            {
                Change(now => now.HasUpdate ? null : new UpdateStatus(UpdateStage.Available));
            }

            return true;
        }
        catch (Exception exception) when (!cancel.IsCancellationRequested)
        {
            failed(exception);
            return false;
        }
        finally
        {
            _updater.Release();
        }
    }

    /// <summary>Checks because the user asked, and shows the answer for a moment.</summary>
    public async Task CheckNowAsync(Func<TimeSpan, CancellationToken, Task> wait, CancellationToken cancel)
    {
        if (!Change(now => now.HasUpdate || now.Stage == UpdateStage.Checking ? null : new UpdateStatus(UpdateStage.Checking)))
        {
            return;
        }

        try
        {
            var answer = new UpdateStatus(await CheckAsync(cancel).ConfigureAwait(false) ? UpdateStage.UpToDate : UpdateStage.CheckFailed);
            if (Change(now => now.Stage == UpdateStage.Checking ? answer : null))
            {
                await wait(AnswerTime, cancel).ConfigureAwait(false);
                Change(now => ReferenceEquals(now, answer) ? UpdateStatus.None : null);
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            // The app is closing.
        }
    }

    /// <returns>True when the app should close so that the update can be installed.</returns>
    public async Task<bool> InstallAsync(CancellationToken cancel)
    {
        if (!Change(now => now.Stage is UpdateStage.Available or UpdateStage.Failed ? new UpdateStatus(UpdateStage.Downloading) : null))
        {
            return false;
        }

        await _updater.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            await updater.DownloadAsync(progress => Change(now => now.Progress == progress ? null : new UpdateStatus(UpdateStage.Downloading, progress)), cancel).ConfigureAwait(false);
            await updater.HandOverAsync(cancel).ConfigureAwait(false);
            return true;
        }
        catch (Exception exception) when (!cancel.IsCancellationRequested)
        {
            failed(exception);
            Change(_ => new UpdateStatus(UpdateStage.Failed));
            return false;
        }
        finally
        {
            _updater.Release();
        }
    }

    /// <param name="next">The new status, or null to leave it.</param>
    private bool Change(Func<UpdateStatus, UpdateStatus?> next)
    {
        UpdateStatus status;
        lock (_lock)
        {
            if (next(Status) is not { } changed)
            {
                return false;
            }

            Status = status = changed;
        }

        Changed?.Invoke(status);
        return true;
    }
}
