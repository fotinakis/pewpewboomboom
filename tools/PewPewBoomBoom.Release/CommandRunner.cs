using System.ComponentModel;
using System.Diagnostics;

namespace PewPewBoomBoom.Release;

/// <summary>A step that can't go on. The message says what to do about it.</summary>
public sealed class ReleaseException(string message) : Exception(message);

public interface ICommandRunner
{
    /// <summary>Runs a program and shows its output.</summary>
    /// <exception cref="ReleaseException">The program failed.</exception>
    void Run(string program, params string[] arguments);

    /// <summary>Runs a program and returns what it printed.</summary>
    /// <exception cref="ReleaseException">The program failed.</exception>
    string Read(string program, params string[] arguments);
}

public sealed class CommandRunner(string folder) : ICommandRunner
{
    public void Run(string program, params string[] arguments) => Start(program, arguments, read: false);

    public string Read(string program, params string[] arguments) => Start(program, arguments, read: true);

    private string Start(string program, string[] arguments, bool read)
    {
        var start = new ProcessStartInfo(program, arguments) { WorkingDirectory = folder, RedirectStandardOutput = read, UseShellExecute = false };
        using var process = Launch(start);
        var output = read ? process.StandardOutput.ReadToEnd().Trim() : "";
        process.WaitForExit();
        return process.ExitCode == 0
            ? output
            : throw new ReleaseException($"{program} {arguments.FirstOrDefault()} failed with code {process.ExitCode}.");
    }

    private static Process Launch(ProcessStartInfo start)
    {
        try
        {
            return Process.Start(start)!;
        }
        catch (Win32Exception exception)
        {
            throw new ReleaseException($"{start.FileName} can't be started. {exception.Message}");
        }
    }
}
