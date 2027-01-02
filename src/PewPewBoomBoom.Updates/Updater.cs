using System.Security.Cryptography;
using PewPewBoomBoom.Core.Updates;

namespace PewPewBoomBoom.Updates;

/// <summary>Starts a downloaded release as the updater.</summary>
public interface IUpdateStarter
{
    /// <summary>Returns when the new version is ready and waits for this process to end. Throws when it can't start.</summary>
    Task StartAsync(string program, CancellationToken cancel);
}

/// <summary>Updates the installed app from its releases page.</summary>
/// <param name="installed">The running version, or null when this copy wasn't installed. Then it never finds updates.</param>
/// <param name="cleanUp">Removes earlier downloads.</param>
public sealed class Updater(SignedReleaseSource source, Version? installed, string downloads, IUpdateStarter starter, Action cleanUp) : IUpdater
{
    private ReleaseManifest? _found;

    public async Task<bool> CheckAsync(CancellationToken cancel)
    {
        if (installed is null)
        {
            return false;
        }

        cleanUp();
        var latest = await source.GetLatestAsync(cancel).ConfigureAwait(false);

        // An older release is never offered, even when it is signed.
        if (ReleaseManifest.TryParseVersion(latest.Version, out var version) && version > installed)
        {
            _found = latest;
        }

        return _found is not null;
    }

    public async Task DownloadAsync(Action<int> progress, CancellationToken cancel)
    {
        Directory.CreateDirectory(downloads);
        await source.DownloadAsync(Found, FileFor(Found), progress, cancel).ConfigureAwait(false);
    }

    public async Task HandOverAsync(CancellationToken cancel)
    {
        var path = FileFor(Found);
        var trusted = false;
        // While this handle is open nothing can change the file, so what is checked here is what runs.
        var program = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        await using (program.ConfigureAwait(false))
        {
            var hash = await SHA256.HashDataAsync(program, cancel).ConfigureAwait(false);
            trusted = program.Length == Found.Size && Convert.ToHexString(hash) == Found.Sha256;
            if (trusted)
            {
                await starter.StartAsync(program.Name, cancel).ConfigureAwait(false);
            }
        }

        if (!trusted)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                // Preserve the verification failure.
            }

            throw new UntrustedReleaseException("The download isn't the file that was signed.");
        }
    }

    private ReleaseManifest Found => _found ?? throw new InvalidOperationException("No update was found.");

    private string FileFor(ReleaseManifest manifest) => Path.Combine(downloads, manifest.PackageFile);
}
