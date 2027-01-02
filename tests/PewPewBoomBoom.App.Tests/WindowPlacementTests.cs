using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace PewPewBoomBoom.App.Tests;

[Trait("Category", "Integration")]
public class WindowPlacementTests
{
    private static Window Open()
    {
        var window = new Window { Title = Guid.NewGuid().ToString(), ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Width = 200, Height = 100 };
        window.Show();
        Sta.Settle();
        return window;
    }

    private static nint Handle(Window window) => new WindowInteropHelper(window).Handle;

    private static bool IsAbove(Window upper, Window lower)
    {
        const uint Previous = 3;
        for (var window = GetWindow(Handle(lower), Previous); window != 0; window = GetWindow(window, Previous))
        {
            if (window == Handle(upper))
            {
                return true;
            }
        }

        return false;
    }

    [Fact]
    public void Moves_windows_behind_and_above_others() => Sta.Run(() =>
    {
        var other = Open();
        var window = Open();
        WindowPlacement.PutBehind(Handle(window));
        Assert.True(IsAbove(other, window));
        WindowPlacement.Raise(Handle(window));
        Assert.True(IsAbove(window, other));
        Assert.False(window.IsActive);
        Assert.False(window.Topmost);
        window.Close();
        other.Close();
    });

    [Fact]
    public void Sees_how_a_programs_window_looks() => Sta.Run(() =>
    {
        using var process = Process.GetCurrentProcess();
        var window = Open();
        Assert.Equal(WindowStart.Behind, WindowPlacement.Of(process, window.Title));
        window.WindowState = WindowState.Minimized;
        Sta.Settle();
        Assert.Equal(WindowStart.Minimized, WindowPlacement.Of(process, window.Title));
        window.Hide();
        Assert.Equal(WindowStart.Tray, WindowPlacement.Of(process, window.Title));
        window.Close();
    });

    [DllImport("user32.dll")]
    private static extern nint GetWindow(nint window, uint relation);
}
