using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PewPewBoomBoom.Windows;

/// <summary>Finds an app's identity, display name and location from a process id, and remembers the answer.</summary>
internal sealed unsafe partial class ProcessNames
{
    private const int QueryLimitedInformation = 0x1000;
    private const int ErrorInsufficientBuffer = 122;
    private readonly Dictionary<int, (long Created, string Key, string Name, string Path)> _cache = [];

    public (string? Key, string Name, string? Path) Get(int processId)
    {
        if (processId <= 0)
        {
            return (null, "", null);
        }

        // Limited access works for elevated and anti-cheat protected processes too.
        var handle = OpenProcess(QueryLimitedInformation, false, processId);
        if (handle == 0)
        {
            return (null, "", null);
        }

        try
        {
            if (!GetProcessTimes(handle, out var created, out _, out _, out _))
            {
                return (null, "", null);
            }

            if (_cache.TryGetValue(processId, out var cached) && cached.Created == created)
            {
                return (cached.Key, cached.Name, cached.Path);
            }

            if (QueryPath(handle) is not { } file)
            {
                return (null, "", null);
            }

            var entry = (created, Path.GetFileName(file).ToLowerInvariant(), DisplayName(file), file);
            _cache[processId] = entry;
            return (entry.Item2, entry.Item3, entry.file);
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    /// <summary>Windows reuses process ids, so forget the ones that no longer have sound.</summary>
    public void KeepOnly(HashSet<int> processIds)
    {
        foreach (var id in _cache.Keys.Where(id => !processIds.Contains(id)).ToList())
        {
            _cache.Remove(id);
        }
    }

    private static string? QueryPath(IntPtr handle)
    {
        Span<char> small = stackalloc char[1024];
        var length = small.Length;
        fixed (char* buffer = small)
        {
            if (QueryFullProcessImageName(handle, 0, buffer, ref length))
            {
                return new string(small[..length]);
            }
        }

        if (Marshal.GetLastWin32Error() != ErrorInsufficientBuffer)
        {
            return null;
        }

        var large = new char[32768];
        length = large.Length;
        fixed (char* buffer = large)
        {
            return QueryFullProcessImageName(handle, 0, buffer, ref length) ? new string(large, 0, length) : null;
        }
    }

    private static string DisplayName(string file)
    {
        try
        {
            var description = FileVersionInfo.GetVersionInfo(file).FileDescription;
            if (!string.IsNullOrWhiteSpace(description))
            {
                return description.Trim();
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Some store apps can't be read. The file name is fine.
        }

        return Path.GetFileNameWithoutExtension(file);
    }

    [LibraryImport("kernel32.dll")]
    private static partial IntPtr OpenProcess(int access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int processId);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryFullProcessImageName(IntPtr process, int flags, char* path, ref int length);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetProcessTimes(IntPtr process, out long creationTime, out long exitTime, out long kernelTime, out long userTime);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr handle);
}
