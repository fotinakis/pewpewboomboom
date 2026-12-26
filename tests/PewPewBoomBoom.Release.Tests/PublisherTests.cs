using System.Security.Cryptography;
using PewPewBoomBoom.Core.Updates;

namespace PewPewBoomBoom.Release.Tests;

public sealed class PublisherTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("ppbb-");
    private readonly ReleaseSettings _settings;
    private readonly SigningKeyStore _keys;
    private readonly FakeCommands _commands;
    private readonly Publisher _publisher;
    private string _latest = "1.1.0";

    public PublisherTests()
    {
        _settings = new ReleaseSettings(_folder.FullName, "App", "owner/repo");
        _keys = new SigningKeyStore(Path.Combine(_folder.FullName, "key.bin"));
        Directory.CreateDirectory(Path.GetDirectoryName(_settings.PublicKeyPath)!);
        File.WriteAllText(_settings.PublicKeyPath, _keys.Create());
        _commands = new FakeCommands();
        _publisher = new Publisher(_settings, _commands, _keys, _ => Task.FromResult(_latest), _ => { });
    }

    public void Dispose() => _folder.Delete(recursive: true);

    [Fact]
    public void Push_tests_first()
    {
        Assert.Equal("abc123", _publisher.Push());
        Assert.Equal(["git", "cargo", "dotnet", "git"], _commands.Ran.Select(c => c.Split(' ')[0]));
        Assert.StartsWith("cargo test", _commands.Ran[1], StringComparison.Ordinal);
        Assert.Equal("dotnet test --nologo", _commands.Ran[2]);
        Assert.Equal("git push origin main", _commands.Ran[3]);
    }

    [Theory]
    [InlineData("git branch", "feature")]
    [InlineData("git status", " M file")]
    [InlineData("git rev-list", "2")]
    public void Push_needs_a_clean_and_current_main(string command, string answer)
    {
        _commands.Answers[command] = answer;
        Assert.Throws<ReleaseException>(() => _publisher.Push());
        Assert.DoesNotContain("git push origin main", _commands.Ran);
    }

    [Theory]
    [InlineData("cargo test")]
    [InlineData("dotnet test")]
    public async Task Failing_tests_stop_a_release(string tests)
    {
        _commands.Fails = tests;
        await Assert.ThrowsAsync<ReleaseException>(() => _publisher.ReleaseAsync("1.1.0", "", false));
        Assert.DoesNotContain(_commands.Ran, c => c.StartsWith("git push", StringComparison.Ordinal) || c.StartsWith("gh", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("1.1")]
    [InlineData("1.0.0")]
    [InlineData("0.9.0")]
    public async Task A_release_needs_a_higher_version(string version)
    {
        await Assert.ThrowsAsync<ReleaseException>(() => _publisher.ReleaseAsync(version, "", false));
        Assert.Empty(_commands.Ran);
    }

    [Fact]
    public async Task A_private_release_is_checked_through_the_GitHub_CLI()
    {
        _commands.Answers["gh repo"] = "PRIVATE";
        _latest = "not asked";
        await _publisher.ReleaseAsync("1.1.0", "", false);
        Assert.StartsWith("gh release download v1.1.0 --repo owner/repo", _commands.Ran[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_damaged_private_release_is_reported()
    {
        _commands.Answers["gh repo"] = "PRIVATE";
        _commands.DamagesUploads = true;
        await Assert.ThrowsAsync<ReleaseException>(() => _publisher.ReleaseAsync("1.1.0", "", false));
    }

    [Fact]
    public async Task A_key_the_app_does_not_know_stops_a_release()
    {
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        await File.WriteAllTextAsync(_settings.PublicKeyPath, other.ExportSubjectPublicKeyInfoPem());
        await Assert.ThrowsAsync<ReleaseException>(() => _publisher.ReleaseAsync("1.1.0", "", false));
        Assert.Empty(_commands.Ran);
    }

    [Fact]
    public async Task A_release_is_signed_and_goes_public_only_when_complete()
    {
        await _publisher.ReleaseAsync("1.1.0", "Notes", false);
        var packages = Path.Combine(_settings.OutputPath, "packages");
        using var key = _keys.Open();
        var manifest = SignedRelease.Open(await File.ReadAllTextAsync(Path.Combine(packages, "release.json")), "App", key);
        Assert.Equal(("1.1.0", "App-Setup.exe", 3L), (manifest.Version, manifest.PackageFile, manifest.Size));

        var create = _commands.Ran[^2];
        Assert.StartsWith("gh release create v1.1.0 --repo owner/repo --draft --target abc123", create, StringComparison.Ordinal);
        Assert.All(new[] { "App-Setup.exe", "release.json" }, file => Assert.Contains(file, create, StringComparison.Ordinal));
        Assert.Equal("gh release edit v1.1.0 --repo owner/repo --draft=false --latest", _commands.Ran[^1]);
    }

    [Fact]
    public async Task Nothing_outside_the_project_decides_what_is_built_in()
    {
        await _publisher.ReleaseAsync("1.1.0", "", false);
        var publish = _commands.Ran.Single(c => c.StartsWith("dotnet publish", StringComparison.Ordinal));
        Assert.Contains("-p:AppId=App -p:ReleasesUrl=https://github.com/owner/repo/releases -p:ReleaseKeyFile=", publish, StringComparison.Ordinal);
        Assert.Contains("-p:InstallPath= ", publish, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_equalizer_plug_in_is_built_before_the_app()
    {
        await _publisher.ReleaseAsync("1.1.0", "", false);
        var plugin = _commands.Ran.FindIndex(c => c.StartsWith("cargo build", StringComparison.Ordinal) && c.EndsWith("--release", StringComparison.Ordinal));
        Assert.InRange(plugin, 0, _commands.Ran.FindIndex(c => c.StartsWith("dotnet publish", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_release_is_a_single_program()
    {
        _commands.PublishesMore = true;
        await Assert.ThrowsAsync<ReleaseException>(() => _publisher.ReleaseAsync("1.1.0", "", false));
        Assert.DoesNotContain(_commands.Ran, c => c.StartsWith("gh", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_failed_upload_never_goes_public()
    {
        _commands.Fails = "gh release create";
        await Assert.ThrowsAsync<ReleaseException>(() => _publisher.ReleaseAsync("1.1.0", "", false));
        Assert.DoesNotContain(_commands.Ran, c => c.StartsWith("gh release edit", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_release_that_friends_cannot_get_is_reported()
    {
        _latest = "1.0.0";
        await Assert.ThrowsAsync<ReleaseException>(() => _publisher.ReleaseAsync("1.1.0", "", false));
    }

    [Fact]
    public async Task A_rehearsal_builds_but_sends_nothing()
    {
        _commands.Answers["gh repo"] = "PRIVATE";
        await _publisher.ReleaseAsync("1.1.0", "", true);
        Assert.Equal(["cargo", "dotnet"], _commands.Ran.Select(c => c.Split(' ')[0]));
        Assert.True(File.Exists(Path.Combine(_settings.OutputPath, "packages", "release.json")));
    }

    /// <summary>Answers like a clean checkout of a public repository whose latest release is 1.0.0.</summary>
    private sealed class FakeCommands : ICommandRunner
    {
        public Dictionary<string, string> Answers { get; } = new()
        {
            ["git branch"] = "main",
            ["git status"] = "",
            ["git rev-list"] = "0",
            ["git rev-parse"] = "abc123",
            ["gh release"] = """[{"tagName":"v1.0.0"}]""",
            ["gh repo"] = "PUBLIC",
        };

        public List<string> Ran { get; } = [];

        public string? Fails { get; set; }

        public bool DamagesUploads { get; set; }

        public bool PublishesMore { get; set; }

        public string Read(string program, params string[] arguments) => Answers[$"{program} {arguments[0]}"];

        public void Run(string program, params string[] arguments)
        {
            var line = $"{program} {string.Join(' ', arguments)}";
            if (Fails is not null && line.StartsWith(Fails, StringComparison.Ordinal))
            {
                throw new ReleaseException("failed");
            }

            Ran.Add(line);
            if (arguments is ["publish", ..])
            {
                var folder = Directory.CreateDirectory(arguments[^1]["-p:PublishDir=".Length..]).FullName;
                File.WriteAllBytes(Path.Combine(folder, "App.exe"), [1, 2, 3]);
                if (PublishesMore)
                {
                    File.WriteAllBytes(Path.Combine(folder, "Extra.dll"), [1]);
                }
            }

            if (arguments is ["release", "download", ..])
            {
                var published = Directory.CreateDirectory(arguments[^1]).FullName;
                foreach (var file in Directory.GetFiles(Path.Combine(published, "..", "packages")))
                {
                    File.Copy(file, Path.Combine(published, Path.GetFileName(file)));
                }

                if (DamagesUploads)
                {
                    File.WriteAllBytes(Path.Combine(published, "App-Setup.exe"), [1, 2, 4]);
                }
            }
        }
    }
}
