using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PewPewBoomBoom.Windows;

/// <summary>Finds an app's identity, display name and location from a process id, and remembers the answer.</summary>
internal sealed class ProcessNames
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
        var path = new char[1024];
        var length = path.Length;
        if (QueryFullProcessImageName(handle, 0, path, ref length))
        {
            return new string(path, 0, length);
        }

        if (Marshal.GetLastWin32Error() != ErrorInsufficientBuffer)
        {
            return null;
        }

        path = new char[32768];
        length = path.Length;
        return QueryFullProcessImageName(handle, 0, path, ref length) ? new string(path, 0, length) : null;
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

    [DllImport("kernel32.dll")]
    private static extern IntPtr OpenProcess(int access, bool inherit, int processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW", SetLastError = true)]
    private static extern bool QueryFullProcessImageName(IntPtr process, int flags, [Out] char[] path, ref int length);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessTimes(IntPtr process, out long creationTime, out long exitTime, out long kernelTime, out long userTime);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);
}
