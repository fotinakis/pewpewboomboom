using System.Net;
using System.Security.Cryptography;
using PewPewBoomBoom.Core.Updates;

namespace PewPewBoomBoom.Updates.Tests;

/// <summary>Stands in for a GitHub releases page with one release on it.</summary>
internal sealed class ReleaseSite : HttpMessageHandler
{
    public const string Root = "https://example.test/releases";

    public ReleaseSite(string version, byte[] package)
    {
        Manifest = new ReleaseManifest("App", version, $"App-{version}-full.nupkg", package.Length, Convert.ToHexString(SHA256.HashData(package)));
        Served = new MemoryStream(package);
        Source = new SignedReleaseSource(new HttpClient(this), new Uri(Root), "App", Key, TimeSpan.FromMilliseconds(300));
    }

    public ECDsa Key { get; } = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public ReleaseManifest Manifest { get; }

    /// <summary>What the site sends for the package, which a test can swap for something else.</summary>
    public Stream Served { get; set; }

    /// <summary>What the site sends as the description, when it isn't the properly signed one.</summary>
    public string? Description { get; set; }

    public SignedReleaseSource Source { get; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        HttpContent? content = request.RequestUri!.AbsoluteUri switch
        {
            $"{Root}/latest/download/release.json" => new StringContent(Description ?? SignedRelease.Sign(Manifest, Key)),
            var url when url == $"{Root}/download/v{Manifest.Version}/{Manifest.PackageFile}" => new StreamContent(Served),
            _ => null,
        };
        return Task.FromResult(new HttpResponseMessage(content is null ? HttpStatusCode.NotFound : HttpStatusCode.OK) { Content = content ?? new StringContent("") });
    }
}

/// <summary>Sends some data and then either fails or goes silent, like a lost connection.</summary>
internal sealed class BrokenStream(int length, bool silent) : Stream
{
    private int _left = length;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (_left == 0)
        {
            if (silent)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            throw new IOException("Connection lost");
        }

        var count = Math.Min(_left, buffer.Length);
        _left -= count;
        return count;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override void Flush() => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
