using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PewPewBoomBoom.Core.Updates;

namespace PewPewBoomBoom.Tests;

public sealed class SignedReleaseTests : IDisposable
{
    private static readonly ReleaseManifest Good = new("App", "1.2.3", "App-1.2.3-full.nupkg", 100, new string('A', 64));

    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public void Dispose() => _key.Dispose();

    [Fact]
    public void A_signed_release_opens_unchanged() => Assert.Equal(Good, SignedRelease.Open(SignedRelease.Sign(Good, _key), "App", _key));

    [Fact]
    public void Another_key_is_refused()
    {
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Assert.Throws<UntrustedReleaseException>(() => SignedRelease.Open(SignedRelease.Sign(Good, other), "App", _key));
    }

    [Fact]
    public void A_changed_release_is_refused()
    {
        var text = JsonNode.Parse(SignedRelease.Sign(Good, _key))!;
        var payload = Encoding.UTF8.GetString(Convert.FromBase64String((string)text["payload"]!));
        text["payload"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(payload.Replace("1.2.3", "9.2.3", StringComparison.Ordinal)));
        Assert.Throws<UntrustedReleaseException>(() => SignedRelease.Open(text.ToJsonString(), "App", _key));
    }

    [Fact]
    public void A_release_of_another_app_is_refused() => Assert.Throws<UntrustedReleaseException>(() => SignedRelease.Open(SignedRelease.Sign(Good, _key), "Other", _key));

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("<html>")]
    [InlineData("""{"payload":"!","signature":"!"}""")]
    [InlineData("""{"payload":"e30=","signature":"AAAA"}""")]
    public void Anything_else_is_refused(string text) => Assert.Throws<UntrustedReleaseException>(() => SignedRelease.Open(text, "App", _key));

    [Fact]
    public void A_signed_but_unusable_release_is_refused()
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(new { appId = "App", version = "1.2.3" });
        var text = JsonSerializer.Serialize(new { payload, signature = _key.SignData(payload, HashAlgorithmName.SHA256) });
        Assert.Throws<UntrustedReleaseException>(() => SignedRelease.Open(text, "App", _key));
        Assert.Throws<ArgumentException>(() => SignedRelease.Sign(Good with { Size = 0 }, _key));
    }
}

public class ReleaseManifestTests
{
    private static readonly ReleaseManifest Good = new("App", "1.2.3", "App-1.2.3-full.nupkg", 100, new string('A', 64));

    [Theory]
    [InlineData("1.2.3", true)]
    [InlineData("0.10.0", true)]
    [InlineData("1.2", false)]
    [InlineData("1.2.3.4", false)]
    [InlineData("01.2.3", false)]
    [InlineData("1.2.3-beta", false)]
    [InlineData("1.2.3\n", false)]
    [InlineData("v1.2.3", false)]
    [InlineData(null, false)]
    public void Versions_are_three_numbers(string? text, bool valid)
    {
        Assert.Equal(valid, ReleaseManifest.TryParseVersion(text, out var version));
        if (valid)
        {
            Assert.Equal(text, ReleaseManifest.Format(version!));
        }
    }

    [Theory]
    [InlineData(@"..\evil.nupkg")]
    [InlineData("a/b.nupkg")]
    [InlineData("setup.exe")]
    [InlineData(".nupkg")]
    [InlineData("")]
    public void The_package_is_a_plain_file_name(string name)
    {
        Assert.True(Good.IsValid);
        Assert.False((Good with { PackageFile = name }).IsValid);
    }

    [Fact]
    public void Size_and_hash_are_checked()
    {
        Assert.False((Good with { Size = 0 }).IsValid);
        Assert.False((Good with { Size = ReleaseManifest.MaximumSize + 1 }).IsValid);
        Assert.False((Good with { Sha256 = "AB" }).IsValid);
        Assert.False((Good with { AppId = "" }).IsValid);
    }
}
