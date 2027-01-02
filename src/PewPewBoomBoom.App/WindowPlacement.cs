using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PewPewBoomBoom.App;

/// <summary>Where windows are among all the others on the screen.</summary>
public static partial class WindowPlacement
{
    private const int Topmost = -1;
    private const int NotTopmost = -2;
    private const int Bottom = 1;

    /// <summary>The window that the user is working in, or 0.</summary>
    public static nint Front => GetForegroundWindow();

    /// <summary>Whether a game, a video or a presentation fills the screen.</summary>
    public static bool IsFullScreenInUse => SHQueryUserNotificationState(out var state) == 0 && state is 2 or 3 or 4;

    /// <summary>How a program's window with this title looks right now. Its menus and tooltips are windows too, but have no title.</summary>
    public static WindowStart Of(Process process, string title)
    {
        nint window = 0;
        while ((window = FindWindowExW(0, window, null, title)) != 0)
        {
            _ = GetWindowThreadProcessId(window, out var owner);
            if (owner == process.Id && IsWindowVisible(window))
            {
                break;
            }
        }

        return window == 0 ? WindowStart.Tray
            : IsIconic(window) ? WindowStart.Minimized
            : window == Front ? WindowStart.Open
            : WindowStart.Behind;
    }

    /// <summary>Puts a window behind the one in use. It never gets the keyboard.</summary>
    public static void PutBehind(nint window)
    {
        // Next to a window that is always on top, this one would become that too.
        var front = Front;
        Place(window, front == 0 || front == window || IsTopmost(front) ? Bottom : front);
    }

    /// <summary>Makes a window visible above the others, without the keyboard. Windows doesn't always let a program take that.</summary>
    public static void Raise(nint window)
    {
        Place(window, Topmost);
        Place(window, NotTopmost);
    }

    private static bool IsTopmost(nint window)
    {
        const int ExtendedStyle = -20;
        const int TopmostStyle = 8;
        return (GetWindowLongW(window, ExtendedStyle) & TopmostStyle) != 0;
    }

    private static void Place(nint window, nint after)
    {
        const uint KeepSizeAndPositionWithoutActivating = 0x13;
        _ = SetWindowPos(window, after, 0, 0, 0, 0, KeepSizeAndPositionWithoutActivating);
    }

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowExW(nint parent, nint after, string? className, string title);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out int process);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint window);

    [LibraryImport("user32.dll")]
    private static partial int GetWindowLongW(nint window, int index);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [LibraryImport("shell32.dll")]
    private static partial int SHQueryUserNotificationState(out int state);
}
