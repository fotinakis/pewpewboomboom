using System.ComponentModel;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace PewPewBoomBoom.App.Tests;

/// <summary>
/// Runs window tests on one UI thread, with the app's theme loaded. The thread has a desktop of its own, so the tests
/// never show a window to whoever is using the PC or take the keyboard from them.
/// </summary>
internal static class Sta
{
    private static readonly TaskCompletionSource<Dispatcher> Ready = new();

    // Kept for the life of the process, because Windows calls it.
    private static readonly ThreadStart Entry = RunThread;

    private static readonly Lazy<Dispatcher> Ui = new(Start);

    private static readonly Lock Turn = new();

    /// <summary>
    /// Runs one test at a time. While a test waits for its window, another one could run in the middle of it, and Windows
    /// would hand the keyboard from one test's window to the other's.
    /// </summary>
    public static void Run(Action test)
    {
        ExceptionDispatchInfo? error = null;
        lock (Turn)
        {
            Ui.Value.Invoke(() =>
            {
                try
                {
                    test();
                }
                catch (Exception exception)
                {
                    error = ExceptionDispatchInfo.Capture(exception);
                }
            });
        }

        error?.Throw();
    }

    public static T Get<T>(Func<T> read)
    {
        var result = default(T);
        Run(() => result = read());
        return result!;
    }

    /// <summary>Lets bindings and layout catch up.</summary>
    public static void Settle() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    /// <summary>
    /// Starts the thread through Windows. A .NET UI thread owns a hidden window from the start, and a thread that has a
    /// window can't change desktops.
    /// </summary>
    private static Dispatcher Start()
    {
        var handle = CreateThread(0, 0, Marshal.GetFunctionPointerForDelegate(Entry), 0, 0, out _);
        if (handle == 0)
        {
            throw new Win32Exception();
        }

        CloseHandle(handle);
        return Ready.Task.GetAwaiter().GetResult();
    }

    private static void RunThread()
    {
        try
        {
            const uint GenericAll = 0x10000000;
            const int ApartmentThreaded = 2;
            var desktop = CreateDesktopW($"PewPewBoomBoomTests-{Environment.ProcessId}", 0, 0, 0, GenericAll, 0);
            if (desktop == 0 || !SetThreadDesktop(desktop))
            {
                throw new Win32Exception();
            }

            Marshal.ThrowExceptionForHR(CoInitializeEx(0, ApartmentThreaded));
            Thread.CurrentThread.IsBackground = true;
            _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/PewPewBoomBoom;component/Theme.xaml", UriKind.Relative) });
            Ready.SetResult(Dispatcher.CurrentDispatcher);
        }
        catch (Exception exception)
        {
            Ready.SetException(exception);
            return;
        }

        Dispatcher.Run();
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint CreateThread(nint security, nint stackSize, nint start, nint parameter, uint flags, out uint id);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(nint handle);

    [DllImport("ole32.dll")]
    private static extern int CoInitializeEx(nint reserved, int apartment);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateDesktopW(string name, nint device, nint mode, int flags, uint access, nint security);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetThreadDesktop(nint desktop);
}
