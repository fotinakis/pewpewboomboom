using System.ComponentModel;
using System.Runtime.InteropServices;

namespace PewPewBoomBoom.Release.Tests;

public class ClipboardTextTests
{
    /// <summary>Runs in a background window station, which has its own clipboard. The user's clipboard is never touched.</summary>
    [Fact]
    public void Reads_text()
    {
        var station = GetProcessWindowStation();
        var own = CreateWindowStationW(null, 0, 0x37F, 0);
        Assert.True(own != 0, new Win32Exception().Message);
        Assert.True(SetProcessWindowStation(own));
        try
        {
            Exception? failure = null;
            var thread = new Thread(() => failure = Record.Exception(() =>
            {
                var desktop = CreateDesktopW("Clipboard", 0, 0, 0, 0x1FF, 0);
                Assert.True(desktop != 0 && SetThreadDesktop(desktop));
                Assert.True(OpenClipboard(0) && EmptyClipboard() && CloseClipboard());
                Assert.Null(ClipboardText.Read());
                Assert.True(OpenClipboard(0) && EmptyClipboard());
                Assert.NotEqual(0, SetClipboardData(13, Marshal.StringToHGlobalUni("Grüße 123")));
                Assert.True(CloseClipboard());
                Assert.Equal("Grüße 123", ClipboardText.Read());
            }));
            thread.Start();
            thread.Join();
            Assert.Null(failure);
        }
        finally
        {
            SetProcessWindowStation(station);
        }
    }

    [DllImport("user32.dll")]
    private static extern nint GetProcessWindowStation();

    [DllImport("user32.dll")]
    private static extern bool SetProcessWindowStation(nint station);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowStationW(string? name, uint flags, uint access, nint security);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateDesktopW(string name, nint device, nint mode, uint flags, uint access, nint security);

    [DllImport("user32.dll")]
    private static extern bool SetThreadDesktop(nint desktop);

    [DllImport("user32.dll")]
    private static extern bool OpenClipboard(nint window);

    [DllImport("user32.dll")]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll")]
    private static extern nint SetClipboardData(uint format, nint memory);

    [DllImport("user32.dll")]
    private static extern bool CloseClipboard();
}
