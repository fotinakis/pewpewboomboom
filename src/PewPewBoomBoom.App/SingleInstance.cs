using System.Runtime.InteropServices;

namespace PewPewBoomBoom.App;

/// <summary>Lets one copy run at a time. Starting another one shows the first.</summary>
public sealed class SingleInstance : IDisposable
{
    private const int AnyProcess = -1;

    private readonly EventWaitHandle _signal;
    private readonly RegisteredWaitHandle _registration;

    private SingleInstance(EventWaitHandle signal, Action shown)
    {
        _signal = signal;
        _registration = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => shown(), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    /// <returns>Null when another copy is running. That copy is told to show itself.</returns>
    public static SingleInstance? TryAcquire(string name, Action shown)
    {
        var signal = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\{name}", out var isFirst);
        if (isFirst)
        {
            return new SingleInstance(signal, shown);
        }

        // Windows only lets the program the user just started hand over the front of the screen.
        _ = AllowSetForegroundWindow(AnyProcess);
        signal.Set();
        signal.Dispose();
        return null;
    }

    public void Dispose()
    {
        _registration.Unregister(null);
        _signal.Dispose();
    }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);
}
