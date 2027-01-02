using System.Security.Cryptography;
using PewPewBoomBoom.Core.Updates;

namespace PewPewBoomBoom.Updates.Tests;

public sealed class UpdaterTests : IDisposable, IUpdateStarter
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("ppbb-");
    private readonly ReleaseSite _site = new("1.1.0", [1, 2, 3]);
    private Action<string>? _started;
    private int _cleanUps;

    private string Downloads => Path.Combine(_folder.FullName, "update");

    private string Download => Path.Combine(Downloads, "App-Setup.exe");

    public void Dispose()
    {
        _site.Dispose();
        _folder.Delete(recursive: true);
    }

    Task IUpdateStarter.StartAsync(string program, CancellationToken cancel)
    {
        _started?.Invoke(program);
        return Task.CompletedTask;
    }

    private Updater Updater(string? installed) => new(_site.Source, installed is null ? null : Version.Parse(installed), Downloads, this, () => _cleanUps++);

    [Theory]
    [InlineData("1.0.9", true)]
    [InlineData("1.1.0", false)]
    [InlineData("1.2.0", false)]
    [InlineData(null, false)]
    public async Task Offers_only_newer_versions_to_an_installed_copy(string? installed, bool offered)
    {
        Assert.Equal(offered, await Updater(installed).CheckAsync(default));
        Assert.Equal(installed is null ? 0 : 1, _cleanUps);
    }

    [Fact]
    public async Task Keeps_only_a_verified_download()
    {
        var updater = Updater("1.0.0");
        await updater.CheckAsync(default);
        _site.Served = new MemoryStream([1, 2, 4]);
        await Assert.ThrowsAsync<UntrustedReleaseException>(() => updater.DownloadAsync(_ => { }, default));
        Assert.Empty(Directory.GetFiles(Downloads));

        _site.Served = new MemoryStream([1, 2, 3]);
        await updater.DownloadAsync(_ => { }, default);
        Assert.Equal([Download], Directory.GetFiles(Downloads));
    }

    [Fact]
    public async Task Starts_exactly_what_was_checked()
    {
        var updater = Updater("1.0.0");
        await updater.CheckAsync(default);
        await updater.DownloadAsync(_ => { }, default);
        var started = false;
        _started = program =>
        {
            started = true;
            Assert.Equal(Download, program);
            Assert.ThrowsAny<IOException>(() => File.WriteAllText(program, "x"));
            Assert.ThrowsAny<Exception>(() => File.Delete(program));
            Assert.ThrowsAny<IOException>(() => File.Move(program, program + "2"));
        };
        await updater.HandOverAsync(default);
        Assert.True(started);
    }

    [Theory]
    [InlineData(new byte[] { 1, 2, 4 })]
    [InlineData(new byte[] { 1, 2, 3, 4 })]
    public async Task Never_starts_a_file_that_changed_after_the_download(byte[] changed)
    {
        var updater = Updater("1.0.0");
        await updater.CheckAsync(default);
        await updater.DownloadAsync(_ => { }, default);
        File.WriteAllBytes(Download, changed);
        _started = _ => Assert.Fail("Started");
        await Assert.ThrowsAsync<UntrustedReleaseException>(() => updater.HandOverAsync(default));
        Assert.False(File.Exists(Download));
    }

    [Fact]
    public async Task Needs_a_check_first()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Updater("1.0.0").DownloadAsync(_ => { }, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Updater("1.0.0").HandOverAsync(default));
    }

    [Fact]
    public async Task Clears_a_found_update_when_latest_is_no_longer_newer()
    {
        var updater = Updater("1.0.0");
        Assert.True(await updater.CheckAsync(default));
        var pulled = new ReleaseManifest("App", "1.0.0", "App-Setup.exe", 3, Convert.ToHexString(SHA256.HashData([1, 2, 3])));
        _site.Description = SignedRelease.Sign(pulled, _site.Key);
        Assert.False(await updater.CheckAsync(default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => updater.DownloadAsync(_ => { }, default));
    }
}
