namespace PewPewBoomBoom.Updates.Tests;

[Trait("Category", "Integration")]
public sealed class InstallFolderTests : IDisposable
{
    // Real programs, told apart by what is added at the end. The version stays readable.
    private static readonly byte[] Program = File.ReadAllBytes(typeof(InstallFolderTests).Assembly.Location);
    private static readonly byte[] Old = [.. Program, 1];
    private static readonly byte[] New = [.. Program, 2];

    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("ppbb-");
    private readonly string _source;
    private readonly InstallFolder _folder;

    public InstallFolderTests()
    {
        _source = Path.Combine(_temp.FullName, "Setup.exe");
        File.WriteAllBytes(_source, New);
        _folder = Open();
    }

    public void Dispose()
    {
        _folder.Dispose();
        _temp.Delete(recursive: true);
    }

    private InstallFolder Open() => new(Path.Combine(_temp.FullName, "Ä pp & 100%"), "App", _source, TimeSpan.FromMilliseconds(400));

    private void InstallOld()
    {
        Directory.CreateDirectory(_folder.Root);
        File.WriteAllBytes(_folder.App, Old);
    }

    private string[] Files() => [.. Directory.GetFileSystemEntries(_folder.Root).Select(f => Path.GetFileName(f)!)];

    [Fact]
    public void Installs_into_a_new_folder()
    {
        Assert.Null(_folder.InstalledVersion);
        _folder.Stage();
        Assert.Null(_folder.InstalledVersion);
        _folder.Swap();
        Assert.Equal(New, File.ReadAllBytes(_folder.App));
        Assert.Equal(new Version(0, 1, 0), _folder.InstalledVersion);
        _folder.CleanUp();
        Assert.Equal(["App.exe"], Files());
    }

    [Fact]
    public void Keeps_the_old_version_until_it_is_dropped()
    {
        InstallOld();
        _folder.Stage();
        Assert.Equal(Old, File.ReadAllBytes(_folder.App));
        _folder.Swap();
        Assert.Equal(New, File.ReadAllBytes(_folder.App));
        _folder.CleanUp();
        _folder.Restore();
        Assert.Equal(Old, File.ReadAllBytes(_folder.App));

        _folder.Stage();
        _folder.Swap();
        _folder.DropPrevious();
        _folder.CleanUp();
        Assert.Equal(["App.exe"], Files());
        Assert.Equal(New, File.ReadAllBytes(_folder.App));
    }

    [Fact]
    public void Restoring_a_first_install_removes_it()
    {
        _folder.Stage();
        _folder.Swap();
        _folder.Restore();
        Assert.Null(_folder.InstalledVersion);
    }

    [Fact]
    public void Nothing_can_change_the_staged_file()
    {
        InstallOld();
        _folder.Stage();
        var staged = Path.Combine(_folder.Root, "App.new");
        Assert.ThrowsAny<IOException>(() => File.AppendAllText(staged, "x"));
        Assert.ThrowsAny<IOException>(() => File.Move(staged, staged + "2"));
        Assert.ThrowsAny<Exception>(() => File.Delete(staged));
        _folder.Swap();
        Assert.Equal(New, File.ReadAllBytes(_folder.App));
    }

    [Fact]
    public void A_locked_app_stays_as_it_is()
    {
        InstallOld();
        _folder.Stage();
        using (new FileStream(_folder.App, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.ThrowsAny<IOException>(_folder.Swap);
        }

        _folder.CleanUp();
        Assert.Equal(Old, File.ReadAllBytes(_folder.App));
    }

    [Fact]
    public async Task Waits_for_a_file_that_is_locked_for_a_moment()
    {
        InstallOld();
        _folder.Stage();
        var scanner = new FileStream(_folder.App, FileMode.Open, FileAccess.Read, FileShare.Read);
        var release = Task.Delay(150).ContinueWith(_ => scanner.Dispose(), TaskScheduler.Default);
        _folder.Swap();
        await release;
        Assert.Equal(New, File.ReadAllBytes(_folder.App));
    }

    /// <summary>What is on disk when setup dies between two steps, and what the next setup makes of it.</summary>
    [Theory]
    [InlineData("partial copy")]
    [InlineData("complete copy")]
    [InlineData("old version kept")]
    [InlineData("swapped")]
    public void An_interrupted_setup_leaves_a_complete_version_and_can_be_repeated(string point)
    {
        InstallOld();
        var staged = Path.Combine(_folder.Root, "App.new");
        switch (point)
        {
            case "partial copy":
                File.WriteAllBytes(staged, New[..1000]);
                break;
            case "complete copy":
                File.WriteAllBytes(staged, New);
                break;
            case "old version kept":
                File.WriteAllBytes(staged, New);
                NativeFiles.AddName(_folder.App, Path.Combine(_folder.Root, "App.old"));
                break;
            default:
                _folder.Stage();
                _folder.Swap();
                break;
        }

        Assert.Equal(point == "swapped" ? New : Old, File.ReadAllBytes(_folder.App));
        using var next = Open();
        next.Stage();
        next.Swap();
        Assert.Equal(New, File.ReadAllBytes(next.App));
        next.DropPrevious();
        next.CleanUp();
        Assert.Equal(["App.exe"], Files());
    }

    [Fact]
    public void An_unproven_version_never_becomes_the_kept_one()
    {
        InstallOld();
        _folder.Stage();
        _folder.Swap();
        using var next = Open();
        next.Stage();
        next.Swap();
        next.Restore();
        Assert.Equal(Old, File.ReadAllBytes(next.App));
    }

    [Fact]
    public async Task The_apps_name_never_goes_missing_during_a_swap()
    {
        InstallOld();
        using var stop = new CancellationTokenSource();
        var missing = 0;
        var watcher = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                if (!File.Exists(_folder.App))
                {
                    missing++;
                }
            }
        });
        for (var i = 0; i < 100; i++)
        {
            _folder.Stage();
            _folder.Swap();
            _folder.Restore();
        }

        await stop.CancelAsync();
        await watcher;
        Assert.Equal(0, missing);
    }

    [Fact]
    public void Clean_up_leaves_files_it_does_not_know()
    {
        InstallOld();
        Directory.CreateDirectory(_folder.Downloads);
        File.WriteAllText(Path.Combine(_folder.Downloads, "Setup.exe"), "x");
        File.WriteAllText(Path.Combine(_folder.Root, "notes.txt"), "x");
        _folder.CleanUp();
        Assert.Equal(["App.exe", "notes.txt"], Files());
    }

    [Fact]
    public void Needs_a_staged_version() => Assert.Throws<InvalidOperationException>(_folder.Swap);
}
