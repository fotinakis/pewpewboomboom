using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace PewPewBoomBoom.App;

/// <summary>Makes the title bar the same color as the window.</summary>
public static partial class TitleBar
{
    // From dwmapi.h.
    private const int UseDarkMode = 20;
    private const int CaptionColor = 35;

    public static void Match(Window window, Color color)
    {
        var handle = new WindowInteropHelper(window).EnsureHandle();
        var dark = 1;
        var caption = ToColorRef(color);

        // Older versions of Windows refuse these and keep their own title bar.
        _ = DwmSetWindowAttribute(handle, UseDarkMode, ref dark, sizeof(int));
        _ = DwmSetWindowAttribute(handle, CaptionColor, ref caption, sizeof(int));
    }

    public static int ToColorRef(Color color) => color.R | (color.G << 8) | (color.B << 16);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
