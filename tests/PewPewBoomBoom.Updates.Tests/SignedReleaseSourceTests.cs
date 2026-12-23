using PewPewBoomBoom.Core.Updates;

namespace PewPewBoomBoom.Updates.Tests;

public sealed class SignedReleaseSourceTests : IDisposable
{
    private static readonly byte[] Package = [.. Enumerable.Range(0, 300_000).Select(i => (byte)i)];

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("ppbb-");
    private readonly ReleaseSite _site = new("1.1.0", Package);

    private string Target => Path.Combine(_folder.FullName, "package.partial");

    public void Dispose()
    {
        _site.Dispose();
        _folder.Delete(recursive: true);
    }

    [Fact]
    public async Task Downloads_what_was_signed()
    {
        var progress = new List<int>();
        var latest = await _site.Source.GetLatestAsync();
        Assert.Equal(_site.Manifest, latest);
        await _site.Source.DownloadAsync(latest, Target, progress.Add);
        Assert.Equal(Package, await File.ReadAllBytesAsync(Target));
        Assert.Equal(100, progress[^1]);
    }

    [Fact]
    public async Task Refuses_a_package_with_one_changed_byte()
    {
        var changed = (byte[])Package.Clone();
        changed[1234] ^= 1;
        _site.Served = new MemoryStream(changed);
        await RefusesAsync<UntrustedReleaseException>();
    }

    [Fact]
    public async Task Refuses_a_package_that_is_cut_short()
    {
        _site.Served = new MemoryStream(Package[..1000]);
        await RefusesAsync<UntrustedReleaseException>();
    }

    [Fact]
    public async Task Stops_reading_a_package_that_is_too_long()
    {
        _site.Served = new MemoryStream([.. Package, .. new byte[1_000_000]]);
        await RefusesAsync<UntrustedReleaseException>();
        Assert.False(_site.Served.CanRead && _site.Served.Position == _site.Served.Length);
    }

    [Fact]
    public async Task A_lost_connection_leaves_nothing_behind()
    {
        _site.Served = new BrokenStream(5000, silent: false);
        await RefusesAsync<IOException>();
    }

    [Fact]
    public async Task A_silent_connection_times_out()
    {
        _site.Served = new BrokenStream(5000, silent: true);
        await RefusesAsync<TimeoutException>();
    }

    [Fact]
    public async Task Refuses_a_description_that_was_not_signed()
    {
        _site.Description = "{}";
        await Assert.ThrowsAsync<UntrustedReleaseException>(() => _site.Source.GetLatestAsync());
        _site.Description = new string(' ', 100_000);
        await Assert.ThrowsAsync<UntrustedReleaseException>(() => _site.Source.GetLatestAsync());
    }

    private async Task RefusesAsync<T>() where T : Exception
    {
        await Assert.ThrowsAsync<T>(() => _site.Source.DownloadAsync(_site.Manifest, Target, _ => { }));
        Assert.False(File.Exists(Target));
    }
}
