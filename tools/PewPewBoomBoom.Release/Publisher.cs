using System.Security.Cryptography;
using System.Text.Json;
using PewPewBoomBoom.Core.Updates;

namespace PewPewBoomBoom.Release;

/// <summary>Where a release comes from and goes to.</summary>
/// <param name="Root">The repository's folder.</param>
/// <param name="Repository">The GitHub repository, such as owner/name.</param>
public sealed record ReleaseSettings(string Root, string AppId, string Repository)
{
    public string PublicKeyPath => Path.Combine(Root, "src", "PewPewBoomBoom.App", "release-key.pem");

    public string OutputPath => Path.Combine(Root, "artifacts", "release");

    public Uri ReleasesUrl => new($"https://github.com/{Repository}/releases");
}

/// <summary>Tests and pushes the code, and builds, signs and publishes releases. Any problem stops it.</summary>
/// <param name="downloadLatest">Downloads the newest published release the way the app does, and returns its version.</param>
public sealed class Publisher(ReleaseSettings settings, ICommandRunner commands, SigningKeyStore keys, Func<ReleaseSettings, Task<string>> downloadLatest, Action<string> say)
{
    private const string Remote = "origin";
    private const string Branch = "main";
    private const string EqTarget = "x86_64-pc-windows-gnu";

    private static readonly string EqProject = Path.Combine("src", "PewPewBoomBoom.EqPlugin", "Cargo.toml");

    /// <summary>Tests what is committed and pushes it.</summary>
    /// <returns>The commit that was pushed.</returns>
    public string Push()
    {
        RequireCleanBranch();
        commands.Run("git", "fetch", Remote, Branch);
        if (commands.Read("git", "rev-list", "--count", $"HEAD..{Remote}/{Branch}") != "0")
        {
            throw new ReleaseException($"{Remote}/{Branch} has commits that aren't here. Pull them first.");
        }

        say("Running the tests");
        commands.Run("cargo", "test", "--manifest-path", EqProject, "--target", EqTarget, "--locked");
        commands.Run("dotnet", "test", "--nologo");
        RequireCleanBranch();
        commands.Run("git", "push", Remote, Branch);
        return commands.Read("git", "rev-parse", "HEAD");
    }

    /// <param name="rehearse">Builds and signs everything, but pushes and publishes nothing.</param>
    public async Task ReleaseAsync(string version, string notes, bool rehearse)
    {
        if (!ReleaseManifest.TryParseVersion(version, out var next))
        {
            throw new ReleaseException("The version must be three numbers, such as 1.2.3.");
        }

        var publicKey = await File.ReadAllTextAsync(settings.PublicKeyPath).ConfigureAwait(false);
        using var key = keys.Open();
        if (!SigningKeyStore.Matches(key, publicKey))
        {
            throw new ReleaseException("The release key on this PC isn't the one in the app. Installed copies would refuse the release.");
        }

        RequireNewer(next);
        if (rehearse)
        {
            RequireCleanBranch();
            var (rehearsed, _) = Build(version, key, publicKey);
            say($"Rehearsal finished. Nothing was published. The files are in {Path.GetDirectoryName(rehearsed[0])}");
            return;
        }

        var isPublic = commands.Read("gh", "repo", "view", settings.Repository, "--json", "visibility", "--jq", ".visibility") == "PUBLIC";
        var commit = Push();
        var (files, manifest) = Build(version, key, publicKey);
        Publish(version, notes, commit, files);

        say("Downloading the published release to check it");
        var published = isPublic ? await downloadLatest(settings).ConfigureAwait(false) : DownloadPrivately(version, publicKey);
        if (published != manifest.Version)
        {
            throw new ReleaseException($"GitHub still offers {published} as the latest release. Check {settings.ReleasesUrl}");
        }

        say($"Released {version}: {settings.ReleasesUrl}/tag/v{version}");
        if (!isPublic)
        {
            say($"{settings.Repository} is private. Installed copies can't see this release until the repository is public.");
        }
    }

    /// <summary>The app downloads without signing in, which a private repository refuses. This checks the same files through the GitHub CLI.</summary>
    private string DownloadPrivately(string version, string publicKey)
    {
        var folder = Path.Combine(settings.OutputPath, "published");
        commands.Run("gh", "release", "download", $"v{version}", "--repo", settings.Repository, "--dir", folder);
        using var trusted = ECDsa.Create();
        trusted.ImportFromPem(publicKey);
        var manifest = SignedRelease.Open(File.ReadAllText(Path.Combine(folder, SignedRelease.FileName)), settings.AppId, trusted);
        var package = Path.Combine(folder, manifest.PackageFile);
        if (new FileInfo(package).Length != manifest.Size || Hash(package) != manifest.Sha256)
        {
            throw new ReleaseException($"The package on GitHub isn't the one that was built. Check {settings.ReleasesUrl}");
        }

        return manifest.Version;
    }

    private void RequireCleanBranch()
    {
        if (commands.Read("git", "branch", "--show-current") != Branch)
        {
            throw new ReleaseException($"Switch to {Branch} first.");
        }

        if (commands.Read("git", "status", "--porcelain").Length > 0)
        {
            throw new ReleaseException("Some changes aren't committed. Commit them first.");
        }
    }

    private void RequireNewer(Version next)
    {
        var json = commands.Read("gh", "release", "list", "--repo", settings.Repository, "--limit", "100", "--json", "tagName");
        foreach (var release in JsonDocument.Parse(json).RootElement.EnumerateArray())
        {
            var tag = release.GetProperty("tagName").GetString()!;
            if (ReleaseManifest.TryParseVersion(tag.TrimStart('v'), out var existing) && existing >= next)
            {
                throw new ReleaseException($"{tag} already exists. The new version must be higher.");
            }
        }
    }

    private (string[] Files, ReleaseManifest Manifest) Build(string version, ECDsa key, string publicKey)
    {
        if (Directory.Exists(settings.OutputPath))
        {
            Directory.Delete(settings.OutputPath, recursive: true);
        }

        var app = Path.Combine(settings.OutputPath, "app");
        var packages = Path.Combine(settings.OutputPath, "packages");
        say($"Building {version}");
        commands.Run("cargo", "build", "--manifest-path", EqProject, "--target", EqTarget, "--locked", "--release");
        commands.Run(
            "dotnet", "publish", "src/PewPewBoomBoom.App", "--nologo", "-c", "Release", "-p:PublishProfile=Standalone", "-p:IsRelease=true",
            // Said here, because the build would otherwise take them from environment variables with these names.
            $"-p:AppId={settings.AppId}", $"-p:ReleasesUrl={settings.ReleasesUrl}", $"-p:ReleaseKeyFile={settings.PublicKeyPath}", "-p:InstallPath=",
            $"-p:Version={version}", $"-p:PublishDir={app}{Path.DirectorySeparatorChar}");
        Directory.CreateDirectory(packages);
        var package = Path.Combine(packages, $"{settings.AppId}-Setup.exe");
        File.Move(OnlyFile(app), package);
        var manifest = new ReleaseManifest(settings.AppId, version, Path.GetFileName(package), new FileInfo(package).Length, Hash(package));
        var signed = SignedRelease.Sign(manifest, key);
        using var trusted = ECDsa.Create();
        trusted.ImportFromPem(publicKey);
        SignedRelease.Open(signed, settings.AppId, trusted);
        var description = Path.Combine(packages, SignedRelease.FileName);
        File.WriteAllText(description, signed);
        return ([package, description], manifest);
    }

    /// <summary>The release stays a hidden draft until every file is there, so the app never sees half of one.</summary>
    private void Publish(string version, string notes, string commit, string[] files)
    {
        var tag = $"v{version}";
        say($"Publishing {version}");
        try
        {
            commands.Run("gh", ["release", "create", tag, "--repo", settings.Repository, "--draft", "--target", commit, "--title", version, "--notes", notes, .. files]);
            commands.Run("gh", "release", "edit", tag, "--repo", settings.Repository, "--draft=false", "--latest");
        }
        catch (ReleaseException exception)
        {
            throw new ReleaseException($"{exception.Message} If a draft of {tag} is left at {settings.ReleasesUrl}, delete it and try again.");
        }
    }

    /// <summary>A release is one program. Anything next to it would be missing on other PCs.</summary>
    private static string OnlyFile(string folder) => Directory.GetFiles(folder, "*", SearchOption.AllDirectories) is [var file]
        ? file
        : throw new ReleaseException($"Expected one file in {folder}.");

    private static string Hash(string file)
    {
        using var stream = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
