using System.IO;
using System.Runtime.InteropServices;

namespace PewPewBoomBoom.App;

/// <summary>
/// Restricts process-wide native DLL loading to System32 and the runtime's own directories, keeping the folder that
/// holds the installer out of the search order.
/// </summary>
public static partial class NativeDllSearch
{
    private const uint LoadLibrarySearchUserDirs = 0x00000400;
    private const uint LoadLibrarySearchSystem32 = 0x00000800;

    public static void Harden()
    {
        _ = SetDllDirectoryW("");
        _ = SetDefaultDllDirectories(LoadLibrarySearchSystem32 | LoadLibrarySearchUserDirs);
        foreach (var directory in TrustedNativeDirectories(AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") as string, Environment.ProcessPath))
        {
            if (Directory.Exists(directory))
            {
                _ = AddDllDirectory(directory);
            }
        }
    }

    public static IReadOnlyList<string> TrustedNativeDirectories(string? searchDirectories, string? processPath)
    {
        if (string.IsNullOrWhiteSpace(searchDirectories))
        {
            return [];
        }

        var exeDirectory = NormalizeDirectory(Path.GetDirectoryName(processPath));
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var trusted = new List<string>();
        foreach (var raw in searchDirectories.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var normalized = NormalizeDirectory(raw);
            if (normalized is null || string.Equals(normalized, exeDirectory, StringComparison.OrdinalIgnoreCase) || !seen.Add(normalized))
            {
                continue;
            }

            trusted.Add(normalized);
        }

        return trusted;
    }

    private static string? NormalizeDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetDllDirectoryW(string path);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetDefaultDllDirectories(uint flags);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial nint AddDllDirectory(string directory);
}
