using System.Security.Cryptography;
using System.Text.Json;

namespace PewPewBoomBoom.Core.Updates;

/// <summary>A release that wasn't signed with the app's release key, or that is for another app.</summary>
public sealed class UntrustedReleaseException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Turns a <see cref="ReleaseManifest"/> into signed text and back. The manifest holds the package's hash, so trusting
/// the signature is enough to trust the package.
/// </summary>
public static class SignedRelease
{
    public const string FileName = "release.json";

    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    public static string Sign(ReleaseManifest manifest, ECDsa privateKey)
    {
        if (!manifest.IsValid)
        {
            throw new ArgumentException("The release description is incomplete.", nameof(manifest));
        }

        var payload = JsonSerializer.SerializeToUtf8Bytes(manifest, Options);
        return JsonSerializer.Serialize(new Envelope(payload, privateKey.SignData(payload, HashAlgorithmName.SHA256)), Options);
    }

    /// <exception cref="UntrustedReleaseException">The text can't be trusted, for any reason.</exception>
    public static ReleaseManifest Open(string text, string appId, ECDsa publicKey)
    {
        try
        {
            var envelope = JsonSerializer.Deserialize<Envelope>(text, Options);
            if (envelope?.Payload is null || envelope.Signature is null || !publicKey.VerifyData(envelope.Payload, envelope.Signature, HashAlgorithmName.SHA256))
            {
                throw new UntrustedReleaseException("The release isn't signed with the release key.");
            }

            var manifest = JsonSerializer.Deserialize<ReleaseManifest>(envelope.Payload, Options);
            return manifest is { IsValid: true } && manifest.AppId == appId
                ? manifest
                : throw new UntrustedReleaseException("The release description is not for this app.");
        }
        catch (Exception exception) when (exception is JsonException or CryptographicException or FormatException)
        {
            throw new UntrustedReleaseException("The release description can't be read.", exception);
        }
    }

    private sealed record Envelope(byte[] Payload, byte[] Signature);
}
