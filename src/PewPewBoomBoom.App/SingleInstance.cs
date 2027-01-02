using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PewPewBoomBoom.App;

/// <summary>Lets one copy run at a time. Starting another one shows the first, and setup can ask it to quit.</summary>
public sealed partial class SingleInstance : IDisposable
{
    private const int AnyProcess = -1;

    private readonly EventWaitHandle _signal;
    private readonly EventWaitHandle _quit;
    private readonly RegisteredWaitHandle _registration;
    private readonly RegisteredWaitHandle _quitRegistration;

    private SingleInstance(string name, EventWaitHandle signal, Action shown, Action quit)
    {
        _signal = signal;
        _quit = new EventWaitHandle(false, EventResetMode.AutoReset, QuitName(name));
        _registration = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => shown(), null, Timeout.Infinite, executeOnlyOnce: false);
        _quitRegistration = ThreadPool.RegisterWaitForSingleObject(_quit, (_, _) => quit(), null, Timeout.Infinite, executeOnlyOnce: true);
    }

    /// <returns>Null when another copy is running. That copy is told to show itself.</returns>
    public static SingleInstance? TryAcquire(string name, Action shown, Action quit)
    {
        try
        {
            var signal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowName(name), out var isFirst);
            if (isFirst)
            {
                return new SingleInstance(name, signal, shown, quit);
            }

            AllowOthersInFront();
            signal.Set();
            signal.Dispose();
        }
        catch (UnauthorizedAccessException)
        {
            // The other copy runs as administrator, so it can't be told.
        }

        return null;
    }

    /// <summary>Asks the running copy to quit and waits for it.</summary>
    /// <returns>Whether no copy is running any more.</returns>
    public static bool Stop(string name, TimeSpan patience)
    {
        try
        {
            return AskToQuit(name, patience);
        }
        catch (UnauthorizedAccessException)
        {
            // It runs as administrator, so it can't be asked.
            return false;
        }
    }

    private static bool AskToQuit(string name, TimeSpan patience)
    {
        var watch = Stopwatch.StartNew();
        while (EventWaitHandle.TryOpenExisting(ShowName(name), out var running))
        {
            running.Dispose();
            if (watch.Elapsed > patience)
            {
                return false;
            }

            if (EventWaitHandle.TryOpenExisting(QuitName(name), out var quit))
            {
                quit.Set();
                quit.Dispose();
            }

            Thread.Sleep(100);
        }

        return true;
    }

    /// <summary>Windows only lets the program the user just used hand over the front of the screen.</summary>
    public static void AllowOthersInFront() => _ = AllowSetForegroundWindow(AnyProcess);

    public void Dispose()
    {
        _registration.Unregister(null);
        _quitRegistration.Unregister(null);
        _quit.Dispose();
        _signal.Dispose();
    }

    private static string ShowName(string name) => $@"Local\{name}";

    private static string QuitName(string name) => $@"Local\{name}.quit";

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AllowSetForegroundWindow(int processId);
}
