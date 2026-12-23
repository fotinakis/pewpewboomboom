using System.Security.Cryptography;
using System.Text;
using PewPewBoomBoom.Core.Updates;
using Velopack;
using Velopack.Logging;
using Velopack.Sources;

namespace PewPewBoomBoom.Updates;

/// <summary>
/// Reads releases from a GitHub releases page. Velopack only hears about a release after its signature is checked, and
/// only gets a package whose size and hash match what was signed.
/// </summary>
/// <param name="releases">The releases page, such as https://github.com/owner/repo/releases.</param>
/// <param name="stallTimeout">How long a download may go without receiving anything.</param>
public sealed class SignedReleaseSource(HttpClient http, Uri releases, string appId, ECDsa publicKey, TimeSpan? stallTimeout = null) : IUpdateSource
{
    private const int MaximumManifestLength = 64 * 1024;

    private readonly string _root = releases.AbsoluteUri.TrimEnd('/');
    private readonly TimeSpan _stallTimeout = stallTimeout ?? TimeSpan.FromSeconds(60);

    public async Task<ReleaseManifest> GetLatestAsync(CancellationToken cancel = default)
    {
        using var content = new MemoryStream();
        await CopyAsync($"{_root}/latest/download/{SignedRelease.FileName}", content, MaximumManifestLength, _ => { }, cancel).ConfigureAwait(false);
        return SignedRelease.Open(Encoding.UTF8.GetString(content.ToArray()), appId, publicKey);
    }

    /// <exception cref="UntrustedReleaseException">The file isn't the one that was signed. It is deleted.</exception>
    public async Task DownloadAsync(ReleaseManifest manifest, string file, Action<int> progress, CancellationToken cancel = default)
    {
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long length;
            var output = new FileStream(file, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
            await using (output.ConfigureAwait(false))
            {
                var url = $"{_root}/download/v{manifest.Version}/{manifest.PackageFile}";
                length = await CopyAsync(url, output, manifest.Size, received => progress((int)(received * 100 / manifest.Size)), cancel, hash).ConfigureAwait(false);
            }

            if (length != manifest.Size || Convert.ToHexString(hash.GetHashAndReset()) != manifest.Sha256)
            {
                throw new UntrustedReleaseException("The download isn't the file that was signed.");
            }
        }
        catch
        {
            File.Delete(file);
            throw;
        }
    }

    async Task<VelopackAssetFeed> IUpdateSource.GetReleaseFeed(IVelopackLogger logger, string? appId, string channel, Guid? stagingId, VelopackAsset? latestLocalRelease)
    {
        var manifest = await GetLatestAsync().ConfigureAwait(false);
        return new VelopackAssetFeed
        {
            Assets =
            [
                new VelopackAsset
                {
                    PackageId = manifest.AppId,
                    Version = SemanticVersion.Parse(manifest.Version),
                    Type = VelopackAssetType.Full,
                    FileName = manifest.PackageFile,
                    Size = manifest.Size,
                    SHA256 = manifest.Sha256,
                },
            ],
        };
    }

    Task IUpdateSource.DownloadReleaseEntry(IVelopackLogger logger, VelopackAsset releaseEntry, string localFile, Action<int> progress, CancellationToken cancelToken) =>
        DownloadAsync(new ReleaseManifest(releaseEntry.PackageId, releaseEntry.Version.ToString(), releaseEntry.FileName, releaseEntry.Size, releaseEntry.SHA256), localFile, progress, cancelToken);

    private async Task<long> CopyAsync(string url, Stream output, long maximum, Action<long> received, CancellationToken cancel, IncrementalHash? hash = null)
    {
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        try
        {
            stall.CancelAfter(_stallTimeout);
            using var response = await http.GetAsync(new Uri(url), HttpCompletionOption.ResponseHeadersRead, stall.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var input = await response.Content.ReadAsStreamAsync(stall.Token).ConfigureAwait(false);
            await using (input.ConfigureAwait(false))
            {
                var buffer = new byte[128 * 1024];
                long total = 0;
                int count;
                while ((count = await input.ReadAsync(buffer, stall.Token).ConfigureAwait(false)) > 0)
                {
                    stall.CancelAfter(_stallTimeout);
                    total += count;
                    if (total > maximum)
                    {
                        throw new UntrustedReleaseException("The download is larger than it should be.");
                    }

                    hash?.AppendData(buffer, 0, count);
                    await output.WriteAsync(buffer.AsMemory(0, count), cancel).ConfigureAwait(false);
                    received(total);
                }

                return total;
            }
        }
        catch (OperationCanceledException exception) when (!cancel.IsCancellationRequested)
        {
            throw new TimeoutException("The download stopped responding.", exception);
        }
    }
}
