using System.Net;
using System.Security.Cryptography;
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
    public void Rejects_a_non_https_releases_url()
    {
        using var http = new HttpClient();
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Assert.Throws<ArgumentException>(() => new SignedReleaseSource(http, new Uri("http://example.test/releases"), "App", key));
    }

    [Fact]
    public async Task Refuses_a_redirect_to_http()
    {
        using var handler = new RedirectToHttpHandler();
        using var http = new HttpClient(handler);
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var source = new SignedReleaseSource(http, new Uri("https://example.test/releases"), "App", key);
        await Assert.ThrowsAsync<UntrustedReleaseException>(() => source.GetLatestAsync());
    }

    [Fact]
    public async Task A_slow_drip_download_hits_the_total_timeout()
    {
        using var handler = new DripHandler();
        using var http = new HttpClient(handler);
        var source = new SignedReleaseSource(http, new Uri(ReleaseSite.Root), "App", _site.Key, stallTimeout: TimeSpan.FromSeconds(5), totalTimeout: TimeSpan.FromMilliseconds(200));
        await Assert.ThrowsAsync<TimeoutException>(() => source.DownloadAsync(_site.Manifest, Target, _ => { }));
        Assert.False(File.Exists(Target));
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

    private sealed class RedirectToHttpHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                RequestMessage = new HttpRequestMessage(HttpMethod.Get, "http://insecure.example.test/release.json"),
                Content = new StringContent("{}"),
            });
    }

    private sealed class DripHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(new DripStream()),
            });
    }

    private sealed class DripStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(30, cancellationToken);
            buffer.Span[0] = 1;
            return 1;
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush() => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
