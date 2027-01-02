using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace PewPewBoomBoom.Updates;

/// <summary>The file calls that .NET doesn't offer.</summary>
internal static partial class NativeFiles
{
    private const uint GenericRead = 0x80000000;
    private const uint Delete = 0x00010000;
    private const uint ShareRead = 1;
    private const uint OpenExisting = 3;
    private const int RenameInformation = 3;

    /// <summary>Opens a file so that nothing else can change, move or replace it, while this handle can still rename it.</summary>
    public static SafeFileHandle OpenToMove(string path)
    {
        var handle = CreateFileW(path, GenericRead | Delete, ShareRead, 0, OpenExisting, 0, 0);
        if (handle.IsInvalid)
        {
            throw Failure(path);
        }

        return handle;
    }

    /// <summary>Renames an open file in one step. A file that has the new name is replaced, and the name never goes missing.</summary>
    public static unsafe void MoveOver(SafeFileHandle file, string target)
    {
        // The structure is a replace flag, a folder handle, the name's length in bytes, and the name.
        var lengthOffset = 2 * nint.Size;
        var nameOffset = lengthOffset + sizeof(int);
        var name = MemoryMarshal.AsBytes(Path.GetFullPath(target).AsSpan());
        var information = new byte[nameOffset + name.Length + sizeof(char)];
        information[0] = 1;
        BitConverter.TryWriteBytes(information.AsSpan(lengthOffset), name.Length);
        name.CopyTo(information.AsSpan(nameOffset));
        fixed (byte* start = information)
        {
            if (!SetFileInformationByHandle(file, RenameInformation, start, (uint)information.Length))
            {
                throw Failure(target);
            }
        }
    }

    /// <summary>Gives a file a second name. Its content stays until both names are gone.</summary>
    public static void AddName(string existing, string added)
    {
        if (!CreateHardLinkW(added, existing, 0))
        {
            throw Failure(added);
        }
    }

    private static IOException Failure(string path)
    {
        var error = new Win32Exception();
        return new IOException($"{error.Message} ({path})", error);
    }

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint creation, uint flags, nint template);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateHardLinkW(string name, string existing, nint security);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool SetFileInformationByHandle(SafeFileHandle file, int kind, byte* information, uint size);
}
