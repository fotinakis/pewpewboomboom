using System.Security.Cryptography;
using System.Text;
using PewPewBoomBoom.Release;
using PewPewBoomBoom.Updates;

if (CommandLine.Parse(args) is not { } line)
{
    Console.Error.WriteLine(CommandLine.Usage);
    return 2;
}

try
{
    var root = Path.GetFullPath(new CommandRunner(Environment.CurrentDirectory).Read("git", "rev-parse", "--show-toplevel"));
    var settings = new ReleaseSettings(root, "PewPewBoomBoom", "fotinakis/pewpewboomboom");
    var keys = new SigningKeyStore(SigningKeyStore.DefaultPath);
    var publisher = new Publisher(settings, new CommandRunner(root), keys, DownloadLatestAsync, Console.WriteLine);
    switch (line.Job)
    {
        case Job.Push:
            publisher.Push();
            break;
        case Job.Release:
            await publisher.ReleaseAsync(line.Value, line.Notes, line.Rehearse);
            break;
        case Job.CreateKey when File.Exists(settings.PublicKeyPath):
            throw new ReleaseException("The app already has a release key. Installed copies would refuse releases signed with another one.");
        case Job.CreateKey:
            File.WriteAllText(settings.PublicKeyPath, keys.Create() + "\n");
            Console.WriteLine($"Created {SigningKeyStore.DefaultPath}. Back it up with: scripts/key.ps1 backup <file>");
            break;
        case Job.BackUpKey:
            var passphrase = ReadPassphrase("New passphrase: ");
            if (passphrase.Length < 12 || passphrase != ReadPassphrase("Again: "))
            {
                throw new ReleaseException("Use the same passphrase twice, with at least 12 characters.");
            }

            using (var file = new StreamWriter(new FileStream(line.Value, FileMode.CreateNew)))
            {
                file.Write(keys.Backup(passphrase));
            }

            Console.WriteLine($"Saved {Path.GetFullPath(line.Value)}");
            break;
        case Job.RestoreKey:
            keys.Restore(File.ReadAllText(line.Value), ReadPassphrase("Passphrase: "), File.ReadAllText(settings.PublicKeyPath));
            Console.WriteLine($"Restored {SigningKeyStore.DefaultPath}");
            break;
    }

    return 0;
}
catch (Exception exception) when (exception is ReleaseException or IOException or CryptographicException or HttpRequestException or TimeoutException or PewPewBoomBoom.Core.Updates.UntrustedReleaseException)
{
    Console.Error.WriteLine($"Stopped: {exception.Message}");
    return 1;
}

static async Task<string> DownloadLatestAsync(ReleaseSettings settings)
{
    using var http = new HttpClient();
    using var key = ECDsa.Create();
    key.ImportFromPem(await File.ReadAllTextAsync(settings.PublicKeyPath));
    var source = new SignedReleaseSource(http, settings.ReleasesUrl, settings.AppId, key);
    var manifest = await source.GetLatestAsync();
    var file = Path.GetTempFileName();
    try
    {
        await source.DownloadAsync(manifest, file, _ => { });
        return manifest.Version;
    }
    finally
    {
        File.Delete(file);
    }
}

static string ReadPassphrase(string prompt)
{
    Console.Write(prompt);
    var text = new StringBuilder();
    while (Console.ReadKey(intercept: true) is { Key: not ConsoleKey.Enter } key)
    {
        if (key.Key == ConsoleKey.Backspace)
        {
            text.Length = Math.Max(0, text.Length - 1);
        }
        else if (!char.IsControl(key.KeyChar))
        {
            text.Append(key.KeyChar);
        }
    }

    Console.WriteLine();
    return text.ToString();
}
