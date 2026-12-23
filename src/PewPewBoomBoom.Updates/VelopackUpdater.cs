using PewPewBoomBoom.Core.Updates;
using Velopack;

namespace PewPewBoomBoom.Updates;

/// <summary>Installs releases with Velopack. A copy of the app that wasn't installed never finds updates.</summary>
/// <param name="restartArguments">What the new version is started with. Asked for when the download is done.</param>
public sealed class VelopackUpdater(UpdateManager manager, Func<IReadOnlyList<string>> restartArguments) : IUpdater
{
    private UpdateInfo? _found;

    public async Task<bool> CheckAsync(CancellationToken cancel)
    {
        if (!manager.IsInstalled)
        {
            return false;
        }

        // An older release is never offered, even when it is signed.
        _found = await manager.CheckForUpdatesAsync().WaitAsync(cancel).ConfigureAwait(false) ?? _found;
        return _found is not null;
    }

    public Task DownloadAsync(Action<int> progress, CancellationToken cancel) => manager.DownloadUpdatesAsync(Found, progress, cancel);

    // Silent, because the installer would otherwise open a window over whatever the user is doing.
    public void InstallAfterExit() => manager.WaitExitThenApplyUpdates(Found.TargetFullRelease, silent: true, restart: true, [.. restartArguments()]);

    private UpdateInfo Found => _found ?? throw new InvalidOperationException("No update was found.");
}
