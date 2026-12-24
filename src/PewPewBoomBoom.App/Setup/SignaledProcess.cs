using System.Diagnostics;

namespace PewPewBoomBoom.App.Setup;

/// <summary>Starts a program and waits for it to say through a named event that it is ready.</summary>
public static class SignaledProcess
{
    /// <param name="arguments">Builds the arguments from the name of the event to set.</param>
    /// <param name="settle">How long the program must keep running after that. Ending normally is fine.</param>
    /// <returns>Whether it got ready. If not, it is ended.</returns>
    public static bool Start(string program, Func<string, IReadOnlyList<string>> arguments, TimeSpan patience, TimeSpan settle, CancellationToken cancel = default)
    {
        var name = $@"Local\PewPewBoomBoom-{Guid.NewGuid():N}";
        using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, name);
        SingleInstance.AllowOthersInFront();
        using var process = Launch(program, arguments(name));
        using var ended = new ManualResetEvent(false) { SafeWaitHandle = new(process.Handle, ownsHandle: false) };
        var isReady = WaitHandle.WaitAny([ready, ended, cancel.WaitHandle], patience) switch
        {
            0 => true,
            1 => ready.WaitOne(0),
            _ => false,
        };
        if (isReady && (!process.WaitForExit(settle) || process.ExitCode == 0))
        {
            return true;
        }

        if (!process.HasExited)
        {
            process.Kill();

            // A driver can hold on to a program that has been ended.
            process.WaitForExit(TimeSpan.FromSeconds(10));
        }

        cancel.ThrowIfCancellationRequested();
        return false;
    }

    public static Process Launch(string program, IReadOnlyList<string> arguments) =>
        Process.Start(new ProcessStartInfo(program, arguments) { UseShellExecute = false, WorkingDirectory = Environment.SystemDirectory })!;

    /// <summary>Tells the program that started this one that it is ready.</summary>
    public static void Confirm(string name)
    {
        if (EventWaitHandle.TryOpenExisting(name, out var ready))
        {
            ready.Set();
            ready.Dispose();
        }
    }
}
