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

/// <summary>
/// Checks for updates on a schedule and when the user asks. Scheduled checks install newer releases automatically,
/// while manual checks offer the update button for the user to click.
/// </summary>
/// <param name="lastFailed">Whether the app is back because the last update didn't work.</param>
[SuppressMessage("Design", "CA1001", Justification = "The semaphore holds nothing to release unless its wait handle is used.")]
public sealed class UpdateFlow(IUpdater updater, Action<Exception> failed, bool lastFailed = false)
{
    public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(6);

    /// <summary>How long the answer to a check stays on screen.</summary>
    public static readonly TimeSpan AnswerTime = TimeSpan.FromSeconds(6);

    private readonly Lock _lock = new();
    private readonly SemaphoreSlim _updater = new(1);
    private readonly UpdateStateMachine _state = new(lastFailed);

    /// <summary>May be raised on any thread.</summary>
    public event Action<UpdateStatus>? Changed;

    public UpdateStatus Status => Read(() => _state.Status);

    /// <summary>Checks now and then at every interval until canceled, automatically installing newer releases.</summary>
    /// <returns>True when the app should close so that the update can be installed.</returns>
    public async Task<bool> RunAsync(Func<TimeSpan, CancellationToken, Task> wait, CancellationToken cancel)
    {
        var skipAutoInstall = lastFailed;
        try
        {
            while (true)
            {
                if (await CheckAndMaybeInstallAsync(autoInstall: !skipAutoInstall, cancel).ConfigureAwait(false))
                {
                    return true;
                }

                skipAutoInstall = false;
                await wait(CheckInterval, cancel).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            // The app is closing.
            return false;
        }
    }

    /// <summary>A failed check is reported and leaves an update that was already found on offer.</summary>
    /// <returns>Whether the check worked.</returns>
    public Task<bool> CheckAsync(CancellationToken cancel) =>
        WithUpdaterAsync(async () => await CheckLockedAsync(offer: true, cancel).ConfigureAwait(false) is not null, cancel);

    /// <summary>Checks because the user asked, and shows the answer for a moment.</summary>
    public async Task CheckNowAsync(Func<TimeSpan, CancellationToken, Task> wait, CancellationToken cancel)
    {
        if (!Transition(_state.TryBeginManualCheck))
        {
            return;
        }

        try
        {
            var succeeded = await WithUpdaterAsync(async () =>
                Read(() => _state.HasHandedOver || _state.Status.Stage != UpdateStage.Checking)
                    ? (bool?)null
                    : await CheckLockedAsync(offer: true, cancel).ConfigureAwait(false) is not null, cancel).ConfigureAwait(false);
            if (succeeded is not { } result)
            {
                return;
            }

            var answer = UpdateStatus.None;
            if (Transition(() => _state.TryFinishManualCheck(result, out answer)))
            {
                await wait(AnswerTime, cancel).ConfigureAwait(false);
                Transition(() => _state.TryClearAnswer(answer));
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            // The app is closing.
        }
    }

    /// <returns>True when the app should close so that the update can be installed.</returns>
    public Task<bool> InstallAsync(CancellationToken cancel) =>
        !Transition(() => _state.TryBeginInstall(requireOffer: true))
            ? Task.FromResult(false)
            : WithUpdaterAsync(() => DownloadAndHandOverLockedAsync(cancel), cancel);

    private Task<bool> CheckAndMaybeInstallAsync(bool autoInstall, CancellationToken cancel) =>
        WithUpdaterAsync(async () =>
        {
            if (Read(() => _state.HasHandedOver))
            {
                return false;
            }

            var hasUpdate = await CheckLockedAsync(offer: !autoInstall, cancel).ConfigureAwait(false);
            if (hasUpdate != true || !autoInstall || !Transition(() => _state.TryBeginInstall(requireOffer: false)))
            {
                return false;
            }

            return await DownloadAndHandOverLockedAsync(cancel).ConfigureAwait(false);
        }, cancel);

    /// <returns>Whether a newer release is available, or null when the check failed.</returns>
    private async Task<bool?> CheckLockedAsync(bool offer, CancellationToken cancel)
    {
        try
        {
            var hasUpdate = await updater.CheckAsync(cancel).ConfigureAwait(false);
            Transition(() => _state.TryApplyCheckResult(hasUpdate, offer));
            return hasUpdate;
        }
        catch (Exception exception) when (!cancel.IsCancellationRequested)
        {
            failed(exception);
            return null;
        }
    }

    private async Task<bool> DownloadAndHandOverLockedAsync(CancellationToken cancel)
    {
        if (Read(() => _state.HasHandedOver))
        {
            return false;
        }

        try
        {
            await updater.DownloadAsync(progress => Transition(() => _state.TryReportProgress(progress)), cancel).ConfigureAwait(false);
            await updater.HandOverAsync(cancel).ConfigureAwait(false);
            lock (_lock)
            {
                _state.MarkHandedOver();
            }

            return true;
        }
        catch (Exception exception) when (!cancel.IsCancellationRequested)
        {
            failed(exception);
            Transition(() =>
            {
                _state.MarkFailed();
                return true;
            });
            return false;
        }
    }

    private async Task<T> WithUpdaterAsync<T>(Func<Task<T>> work, CancellationToken cancel)
    {
        await _updater.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            return await work().ConfigureAwait(false);
        }
        finally
        {
            _updater.Release();
        }
    }

    private T Read<T>(Func<T> read)
    {
        lock (_lock)
        {
            return read();
        }
    }

    private bool Transition(Func<bool> change)
    {
        UpdateStatus status;
        lock (_lock)
        {
            if (!change())
            {
                return false;
            }

            status = _state.Status;
        }

        Changed?.Invoke(status);
        return true;
    }
}
