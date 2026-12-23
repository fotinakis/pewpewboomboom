using System.Security.Cryptography;

namespace PewPewBoomBoom.Release;

/// <summary>
/// Keeps the private release key in a file that only this Windows account can open. A backup is protected by a
/// passphrase instead, so it can be restored on another PC.
/// </summary>
public sealed class SigningKeyStore(string path)
{
    private static readonly PbeParameters BackupProtection = new(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 600_000);

    public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".pewpewboomboom", "release-key.bin");

    /// <returns>The public half, which goes into the app.</returns>
    public string Create()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Save(key);
        return key.ExportSubjectPublicKeyInfoPem();
    }

    public ECDsa Open()
    {
        if (!File.Exists(path))
        {
            throw new ReleaseException($"There is no release key at {path}. Restore it from your backup.");
        }

        var bytes = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
        try
        {
            var key = ECDsa.Create();
            key.ImportPkcs8PrivateKey(bytes, out _);
            return key;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    public string Backup(string passphrase)
    {
        using var key = Open();
        return key.ExportEncryptedPkcs8PrivateKeyPem(passphrase, BackupProtection);
    }

    public void Restore(string backup, string passphrase, string publicKey)
    {
        using var key = ECDsa.Create();
        try
        {
            key.ImportFromEncryptedPem(backup, passphrase);
        }
        catch (Exception exception) when (exception is CryptographicException or ArgumentException)
        {
            throw new ReleaseException("The backup can't be opened. Check the file and the passphrase.");
        }

        if (!Matches(key, publicKey))
        {
            throw new ReleaseException("This backup is for a different key than the one in the app.");
        }

        Save(key);
    }

    /// <summary>Whether the app trusts what this key signs.</summary>
    public static bool Matches(ECDsa privateKey, string publicKey)
    {
        using var known = ECDsa.Create();
        known.ImportFromPem(publicKey);
        return privateKey.ExportSubjectPublicKeyInfo().AsSpan().SequenceEqual(known.ExportSubjectPublicKeyInfo());
    }

    private void Save(ECDsa key)
    {
        if (File.Exists(path))
        {
            throw new ReleaseException($"There is already a release key at {path}. It is never replaced.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var bytes = key.ExportPkcs8PrivateKey();
        try
        {
            File.WriteAllBytes(path, ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }
}
