using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace PewPewBoomBoom.App.Setup;

/// <summary>Starts a program and waits for it to say through a named event that it is ready.</summary>
public static partial class SignaledProcess
{
    public static bool IsValidSignalName(string? name) => name is not null && SignalNamePattern().IsMatch(name);

    /// <param name="arguments">Builds the arguments from the name of the event to set.</param>
    /// <param name="settle">How long the program must keep running after that. Ending normally is fine.</param>
    /// <returns>Whether it got ready. If not, it is ended.</returns>
    public static bool Start(string program, Func<string, IReadOnlyList<string>> arguments, TimeSpan patience, TimeSpan settle, CancellationToken cancel = default)
    {
        var name = $@"Local\PewPewBoomBoom-{Guid.NewGuid():N}";
        using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, name);
        SingleInstance.AllowOthersInFront();
        using var process = Launch(program, arguments(name));
        using var ended = new ProcessWaitHandle(process.Handle);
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
            try
            {
                process.Kill();
            }
            catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
            {
                // Exited between the check and Kill.
            }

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
        if (!IsValidSignalName(name))
        {
            return;
        }

        if (EventWaitHandle.TryOpenExisting(name, out var ready))
        {
            ready.Set();
            ready.Dispose();
        }
    }

    [GeneratedRegex(@"\ALocal\\PewPewBoomBoom-[0-9a-f]{32}\z")]
    private static partial Regex SignalNamePattern();

    private sealed class ProcessWaitHandle : WaitHandle
    {
        public ProcessWaitHandle(nint handle) => SafeWaitHandle = new SafeWaitHandle(handle, ownsHandle: false);
    }
}
