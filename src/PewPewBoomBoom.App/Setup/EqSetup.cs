using System.ComponentModel;
using System.Diagnostics;
using PewPewBoomBoom.Windows.Equalizer;

namespace PewPewBoomBoom.App.Setup;

public enum EqSetupResult
{
    Done,

    /// <summary>The user said no to Windows' question.</summary>
    Canceled,
    Failed,
}

/// <summary>
/// Installs and removes the equalizer. Only an administrator can, so the app starts itself once more for this and
/// Windows asks the user.
/// </summary>
public static class EqSetup
{
    private const string InstallArgument = "--install-eq";
    private const string RemoveArgument = "--remove-eq";
    private const int CanceledByUser = 1223;

    public static Task<EqSetupResult> InstallAsync(IReadOnlyList<string> deviceIds) => Task.Run(() => Start([InstallArgument, .. deviceIds]));

    public static EqSetupResult Remove() => Start([RemoveArgument]);

    /// <summary>Does the work when this copy of the app was started for it.</summary>
    /// <returns>The exit code, or null when the app was started for something else.</returns>
    public static int? Run(string[] arguments, Func<EqInstaller> installer, Action<Exception> failed)
    {
        Action<EqInstaller>? work = arguments switch
        {
            [InstallArgument, .. var deviceIds] => i => i.Install(deviceIds),
            [RemoveArgument] => i => i.Remove(),
            _ => null,
        };
        if (work is null)
        {
            return null;
        }

        try
        {
            work(installer());
            return 0;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            failed(exception);
            return 1;
        }
    }

    private static EqSetupResult Start(IReadOnlyList<string> arguments)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(start)!;
            process.WaitForExit();
            return process.ExitCode == 0 ? EqSetupResult.Done : EqSetupResult.Failed;
        }
        catch (Win32Exception exception)
        {
            return exception.NativeErrorCode == CanceledByUser ? EqSetupResult.Canceled : EqSetupResult.Failed;
        }
    }
}
