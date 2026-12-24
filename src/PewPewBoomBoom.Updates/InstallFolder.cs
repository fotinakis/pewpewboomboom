using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;
using PewPewBoomBoom.Core.Updates;

namespace PewPewBoomBoom.Updates;

/// <summary>The install folder on disk. Losing power at any point leaves the app's file as one complete version.</summary>
/// <param name="path">The folder.</param>
/// <param name="appId">The app's name, which is also its file name.</param>
/// <param name="source">The program that gets installed.</param>
/// <param name="patience">How long to wait for a file that another program holds, such as a virus scanner.</param>
public sealed class InstallFolder(string path, string appId, string source, TimeSpan? patience = null) : IInstallFolder, IDisposable
{
    private readonly TimeSpan _patience = patience ?? TimeSpan.FromSeconds(15);
    private SafeFileHandle? _staged;

    public string Root { get; } = Path.GetFullPath(path);

    public string App => Path.Combine(Root, $"{appId}.exe");

    /// <summary>Where the app downloads a new version.</summary>
    public string Downloads => Path.Combine(Root, "update");

    private string Staged => Path.Combine(Root, $"{appId}.new");

    private string Previous => Path.Combine(Root, $"{appId}.old");

    public Version? InstalledVersion
    {
        get
        {
            // While a version is kept, the one in use hasn't proved that it works.
            var known = File.Exists(Previous) ? Previous : App;
            if (!File.Exists(known))
            {
                return null;
            }

            // A damaged file has no version, and any version may replace it.
            var found = FileVersionInfo.GetVersionInfo(known);
            return new Version(found.FileMajorPart, found.FileMinorPart, found.FileBuildPart);
        }
    }

    public void Stage()
    {
        Directory.CreateDirectory(Root);
        Release();
        Patiently(() => File.Delete(Staged));
        byte[] expected;
        using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            expected = SHA256.HashData(input);
            input.Position = 0;
            using var output = new FileStream(Staged, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            input.CopyTo(output);
            output.Flush(flushToDisk: true);
        }

        // From here on nothing else can change the file, and the same handle later puts it in place.
        Patiently(() => _staged = NativeFiles.OpenToMove(Staged));
        if (!Hash(_staged!).AsSpan().SequenceEqual(expected))
        {
            throw new IOException("The copy in the install folder isn't the same as the original.");
        }
    }

    public void Swap()
    {
        var staged = _staged ?? throw new InvalidOperationException("Nothing is staged.");

        // A version that is already kept is the last one known to work, so it stays.
        if (File.Exists(App) && !File.Exists(Previous))
        {
            NativeFiles.AddName(App, Previous);
        }

        Patiently(() => NativeFiles.MoveOver(staged, App));
        Release();
    }

    public void Restore() => Patiently(() =>
    {
        if (!File.Exists(Previous))
        {
            File.Delete(App);
            return;
        }

        using var previous = NativeFiles.OpenToMove(Previous);
        NativeFiles.MoveOver(previous, App);
    });

    public void DropPrevious() => Attempt(() => File.Delete(Previous));

    public void CleanUp()
    {
        Release();
        Attempt(() => File.Delete(Staged));
        Attempt(() =>
        {
            if (Directory.Exists(Downloads))
            {
                Directory.Delete(Downloads, recursive: true);
            }
        });
    }

    public void Dispose() => Release();

    private static byte[] Hash(SafeFileHandle file)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[1024 * 1024];
        long position = 0;
        int count;
        while ((count = RandomAccess.Read(file, buffer, position)) > 0)
        {
            hash.AppendData(buffer, 0, count);
            position += count;
        }

        return hash.GetHashAndReset();
    }

    private static void Attempt(Action work)
    {
        try
        {
            work();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Still in use. The next clean-up gets it.
        }
    }

    private void Patiently(Action work)
    {
        var watch = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                work();
                return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException && watch.Elapsed < _patience)
            {
                Thread.Sleep(100);
            }
        }
    }

    private void Release()
    {
        _staged?.Dispose();
        _staged = null;
    }
}
