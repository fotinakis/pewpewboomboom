using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.App;

/// <summary>
/// Reads and sets where a window is through Windows itself. WPF's own units change with the scaling of the screen, so
/// they can't name a spot on a desktop with several.
/// </summary>
public static partial class WindowBounds
{
    private const uint NoZOrder = 0x4;
    private const uint NoActivate = 0x10;
    private const uint NoOwnerZOrder = 0x200;
    private const int RestoreToMaximized = 2;
    private const int ActivationHook = 5;

    private delegate bool MonitorCallback(nint monitor, nint context, nint rectangle, nint data);

    private delegate nint HookCallback(int code, nint wParam, nint lParam);

    /// <summary>The usable part of every screen.</summary>
    public static IReadOnlyList<ScreenArea> Screens()
    {
        var screens = new List<ScreenArea>();
        _ = EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            if (TryArea(monitor, out var screen, out _))
            {
                screens.Add(screen);
            }

            return true;
        }, 0);
        return screens;
    }

    /// <summary>Where the window is now, or null when it is minimized.</summary>
    public static WindowPlace? Read(nint window)
    {
        var placement = new Placement { Length = Marshal.SizeOf<Placement>() };
        if (IsIconic(window) || !GetWindowPlacement(window, ref placement))
        {
            return null;
        }

        if (!IsZoomed(window))
        {
            // A window that is snapped to a side is remembered there.
            return GetWindowRect(window, out var bounds) ? Place(bounds, 0, 0, Screens(), false) : null;
        }

        // The spot to return to can be on another screen. What counts is the one the window fills.
        const uint Nearest = 2;
        if (!TryArea(MonitorFromWindow(window, Nearest), out var screen, out var whole))
        {
            return null;
        }

        return WindowFitter.Fit(Place(placement.Normal, screen.X - whole.Left, screen.Y - whole.Top, Screens(), true), [screen]);
    }

    /// <summary>Moves a window without showing it or giving it the keyboard.</summary>
    public static void Move(nint window, WindowPlace place)
    {
        // Arriving on a screen with other scaling makes Windows resize the window, so the size is set again.
        for (var i = 0; i < 2; i++)
        {
            _ = SetWindowPos(window, 0, place.X, place.Y, place.Width, place.Height, NoZOrder | NoActivate | NoOwnerZOrder);
        }
    }

    /// <summary>Opens a minimized window the way it was, maximized or not.</summary>
    public static void Restore(nint window)
    {
        const int ShowRestored = 9;
        _ = ShowWindow(window, ShowRestored);
    }

    /// <summary>Lets a minimized window open maximized.</summary>
    public static void RestoreMaximized(nint window)
    {
        const int ShowMinimizedWithoutActivating = 7;
        var placement = new Placement { Length = Marshal.SizeOf<Placement>() };
        if (GetWindowPlacement(window, ref placement))
        {
            placement.Flags |= RestoreToMaximized;
            placement.Show = ShowMinimizedWithoutActivating;
            _ = SetWindowPlacement(window, ref placement);
        }
    }

    /// <summary>Maximizes a visible window where it is among the others. Windows would bring it to the front and give it the keyboard.</summary>
    public static void MaximizeInPlace(Window window)
    {
        var source = HwndSource.FromHwnd(new WindowInteropHelper(window).Handle);
        if (source is null)
        {
            window.WindowState = WindowState.Maximized;
            return;
        }

        HookCallback refuse = RefuseActivation;
        var hook = SetWindowsHookExW(ActivationHook, refuse, 0, GetCurrentThreadId());
        source.AddHook(StayInPlace);
        try
        {
            window.WindowState = WindowState.Maximized;
        }
        finally
        {
            source.RemoveHook(StayInPlace);
            if (hook != 0)
            {
                _ = UnhookWindowsHookEx(hook);
            }

            GC.KeepAlive(refuse);
        }
    }

    /// <summary>Maximizing activates a window on its own, whatever its position flags say.</summary>
    private static nint RefuseActivation(int code, nint wParam, nint lParam)
    {
        const int Activate = 5;
        return code == Activate ? 1 : CallNextHookEx(0, code, wParam, lParam);
    }

    private static nint StayInPlace(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        const int PositionChanging = 0x46;
        if (message == PositionChanging)
        {
            var position = Marshal.PtrToStructure<Position>(lParam);
            position.Flags |= NoZOrder | NoActivate | NoOwnerZOrder;
            Marshal.StructureToPtr(position, lParam, false);
        }

        return 0;
    }

    private static WindowPlace Place(Rectangle bounds, int offsetX, int offsetY, IReadOnlyList<ScreenArea> screens, bool maximized)
    {
        var place = new WindowPlace(bounds.Left + offsetX, bounds.Top + offsetY, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top, 1, maximized);
        return place with { Scale = WindowFitter.ScreenOf(place, screens)?.Scale ?? 1 };
    }

    private static bool TryArea(nint monitor, out ScreenArea screen, out Rectangle whole)
    {
        const double NormalDpi = 96;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == 0 || !GetMonitorInfoW(monitor, ref info))
        {
            screen = default!;
            whole = default;
            return false;
        }

        var scale = GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 ? dpi / NormalDpi : 1;
        whole = info.Whole;
        screen = new ScreenArea(info.Work.Left, info.Work.Top, info.Work.Right - info.Work.Left, info.Work.Bottom - info.Work.Top, scale);
        return true;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayMonitors(nint context, nint clip, MonitorCallback callback, nint data);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);

    [LibraryImport("shcore.dll")]
    private static partial int GetDpiForMonitor(nint monitor, int kind, out uint x, out uint y);

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromWindow(nint window, uint otherwise);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsZoomed(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint window, out Rectangle bounds);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowPlacement(nint window, ref Placement placement);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPlacement(nint window, ref Placement placement);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint window, int command);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetWindowsHookExW(int kind, HookCallback callback, nint module, uint thread);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnhookWindowsHookEx(nint hook);

    [LibraryImport("user32.dll")]
    private static partial nint CallNextHookEx(nint hook, int code, nint wParam, nint lParam);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();

    [StructLayout(LayoutKind.Sequential)]
    private struct Rectangle
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Placement
    {
        public int Length;
        public int Flags;
        public int Show;
        public int MinimizedX;
        public int MinimizedY;
        public int MaximizedX;
        public int MaximizedY;
        public Rectangle Normal;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Position
    {
        public nint Window;
        public nint After;
        public int X;
        public int Y;
        public int Width;
        public int Height;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Rectangle Whole;
        public Rectangle Work;
        public uint Flags;
    }
}
