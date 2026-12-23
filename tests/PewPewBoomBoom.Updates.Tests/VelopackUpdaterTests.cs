using Velopack;
using Velopack.Locators;

namespace PewPewBoomBoom.Updates.Tests;

public sealed class VelopackUpdaterTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("ppbb-");

    public void Dispose() => _folder.Delete(recursive: true);

    private VelopackUpdater Updater(ReleaseSite site, string installed) =>
        new(new UpdateManager(site.Source, null, new TestVelopackLocator("App", installed, _folder.FullName)), () => []);

    [Theory]
    [InlineData("1.0.9", true)]
    [InlineData("1.1.0", false)]
    [InlineData("1.2.0", false)]
    public async Task Offers_only_newer_versions(string installed, bool offered)
    {
        using var site = new ReleaseSite("1.1.0", [1, 2, 3]);
        Assert.Equal(offered, await Updater(site, installed).CheckAsync(default));
    }

    [Fact]
    public async Task Keeps_a_package_only_once_it_is_verified()
    {
        using var site = new ReleaseSite("1.1.0", [1, 2, 3]);
        var updater = Updater(site, "1.0.0");
        await updater.CheckAsync(default);
        site.Served = new MemoryStream([1, 2, 4]);
        await Assert.ThrowsAnyAsync<Exception>(() => updater.DownloadAsync(_ => { }, default));
        Assert.Empty(_folder.GetFiles("*.nupkg*"));

        site.Served = new MemoryStream([1, 2, 3]);
        await updater.DownloadAsync(_ => { }, default);
        Assert.Equal(site.Manifest.PackageFile, Assert.Single(_folder.GetFiles("*.nupkg*")).Name);
    }

    [Fact]
    public async Task Needs_a_check_before_a_download()
    {
        using var site = new ReleaseSite("1.1.0", [1]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Updater(site, "1.0.0").DownloadAsync(_ => { }, default));
        Assert.Throws<InvalidOperationException>(() => Updater(site, "1.0.0").InstallAfterExit());
    }
}
