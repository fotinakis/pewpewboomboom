using System.Runtime.InteropServices;

namespace PewPewBoomBoom.Release;

/// <summary>Reads text from the Windows clipboard.</summary>
public static partial class ClipboardText
{
    private const uint UnicodeText = 13;

    /// <returns>Null when the clipboard has no text.</returns>
    public static string? Read()
    {
        // Another program can hold the clipboard for a moment.
        for (var attempt = 1; !OpenClipboard(0); attempt++)
        {
            if (attempt == 10)
            {
                throw new ReleaseException("Another program is using the clipboard. Try again.");
            }

            Thread.Sleep(20);
        }

        try
        {
            var data = GetClipboardData(UnicodeText);
            var text = data == 0 ? 0 : GlobalLock(data);
            if (text == 0)
            {
                return null;
            }

            try
            {
                return Marshal.PtrToStringUni(text);
            }
            finally
            {
                GlobalUnlock(data);
            }
        }
        finally
        {
            CloseClipboard();
        }
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenClipboard(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseClipboard();

    [LibraryImport("user32.dll")]
    private static partial nint GetClipboardData(uint format);

    [LibraryImport("kernel32.dll")]
    private static partial nint GlobalLock(nint memory);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalUnlock(nint memory);
}
