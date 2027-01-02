using System.Security.Cryptography;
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
    var prompt = new PassphrasePrompt(() => Console.ReadKey(intercept: true), ClipboardText.Read, Console.Write);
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
            var backup = keys.Backup(prompt.ReadTwice());
            using (var file = new StreamWriter(new FileStream(line.Value, FileMode.CreateNew)))
            {
                file.Write(backup);
            }

            Console.WriteLine($"Saved {Path.GetFullPath(line.Value)}");
            break;
        case Job.RestoreKey:
            keys.Restore(File.ReadAllText(line.Value), prompt.Read("Passphrase: "), File.ReadAllText(settings.PublicKeyPath));
            Console.WriteLine($"Restored {SigningKeyStore.DefaultPath}");
            break;
    }

    return 0;
}
catch (Exception exception) when (exception is ReleaseException or IOException or UnauthorizedAccessException or CryptographicException or HttpRequestException or TimeoutException or PewPewBoomBoom.Core.Updates.UntrustedReleaseException)
{
    Console.Error.WriteLine($"Stopped: {exception.Message}");
    return 1;
}

static async Task<string> DownloadLatestAsync(ReleaseSettings settings)
{
    using var http = new HttpClient();
    http.DefaultRequestHeaders.UserAgent.ParseAdd("PewPewBoomBoom-Release/1.0");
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
