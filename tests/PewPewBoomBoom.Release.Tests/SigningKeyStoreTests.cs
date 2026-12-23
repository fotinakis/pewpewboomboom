using System.Security.Cryptography;
using System.Text;

namespace PewPewBoomBoom.Release.Tests;

public sealed class SigningKeyStoreTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("ppbb-");

    public void Dispose() => _folder.Delete(recursive: true);

    private SigningKeyStore Store(string name = "key.bin") => new(Path.Combine(_folder.FullName, "keys", name));

    [Fact]
    public void Keeps_the_key_protected_on_disk()
    {
        var publicKey = Store().Create();
        using var key = Store().Open();
        Assert.True(SigningKeyStore.Matches(key, publicKey));
        Assert.DoesNotContain("PRIVATE", publicKey, StringComparison.Ordinal);
        var stored = File.ReadAllBytes(Path.Combine(_folder.FullName, "keys", "key.bin"));
        Assert.Equal(-1, stored.AsSpan().IndexOf(key.ExportPkcs8PrivateKey().AsSpan(40, 32)));
    }

    [Fact]
    public void Never_replaces_a_key()
    {
        Store().Create();
        Assert.Throws<ReleaseException>(() => Store().Create());
    }

    [Fact]
    public void A_missing_key_is_explained() => Assert.Throws<ReleaseException>(() => Store().Open());

    [Fact]
    public void A_backup_restores_the_same_key()
    {
        var publicKey = Store().Create();
        var backup = Store().Backup("correct horse battery");
        Assert.Contains("ENCRYPTED", backup, StringComparison.Ordinal);

        var restored = Store("restored.bin");
        Assert.Throws<ReleaseException>(() => restored.Restore(backup, "wrong", publicKey));
        restored.Restore(backup, "correct horse battery", publicKey);
        using var key = restored.Open();
        Assert.True(SigningKeyStore.Matches(key, publicKey));
    }

    [Fact]
    public void A_backup_of_another_key_is_refused()
    {
        Store().Create();
        var other = Store("other.bin").Create();
        Assert.Throws<ReleaseException>(() => Store("restored.bin").Restore(Store().Backup("passphrase"), "passphrase", other));
    }
}
