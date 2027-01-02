using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using PewPewBoomBoom.Windows;

namespace PewPewBoomBoom.App;

public enum EqElevationResult
{
    Succeeded,
    Cancelled,
    Failed,
}

/// <summary>
/// Handles the single one-time elevated helper invocation (`--enable-eq` / `--disable-eq`) while keeping
/// the main application running without admin rights.
/// </summary>
public static class EqElevation
{
    public const string EnableEqArgument = "--enable-eq";
    public const string DisableEqArgument = "--disable-eq";
    public const string EmbeddedDllResourceName = "eq/PewPewBoomBoom.Apo.dll";
    private const int ErrorCancelled = 1223;

    public static int? TryRunCommand(string[] arguments, Action<Exception>? log = null)
    {
        var enable = arguments.Contains(EnableEqArgument, StringComparer.OrdinalIgnoreCase);
        var disable = arguments.Contains(DisableEqArgument, StringComparer.OrdinalIgnoreCase);
        if (!enable && !disable)
        {
            return null;
        }

        try
        {
            if (enable)
            {
                var tempDll = Path.Combine(Path.GetTempPath(), $"PewPewBoomBoom.Apo.{Guid.NewGuid():N}.dll");
                try
                {
                    if (!TryExtractEmbeddedDll(tempDll))
                    {
                        throw new FileNotFoundException("The EQ audio plug-in DLL could not be found.");
                    }

                    ApoInstaller.Install(tempDll);
                }
                finally
                {
                    if (File.Exists(tempDll))
                    {
                        File.Delete(tempDll);
                    }
                }
            }
            else
            {
                ApoInstaller.Uninstall();
            }

            return 0;
        }
        catch (Exception exception)
        {
            log?.Invoke(exception);
            return 1;
        }
    }

    public static bool TryExtractEmbeddedDll(string destinationPath)
    {
        var directory = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using var stream = typeof(EqElevation).Assembly.GetManifestResourceStream(EmbeddedDllResourceName);
        if (stream is not null)
        {
            using var output = File.Create(destinationPath);
            stream.CopyTo(output);
            return true;
        }

        var devPath = FindDevDll();
        if (devPath is not null && File.Exists(devPath))
        {
            File.Copy(devPath, destinationPath, overwrite: true);
            return true;
        }

        return false;
    }

    public static async Task<EqElevationResult> RunElevatedAsync(bool enable, CancellationToken ct = default)
    {
        var exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe))
        {
            return EqElevationResult.Failed;
        }

        var info = new ProcessStartInfo(exe)
        {
            UseShellExecute = true,
            Verb = "runas",
            Arguments = enable ? EnableEqArgument : DisableEqArgument,
        };

        try
        {
            using var process = Process.Start(info);
            if (process is null)
            {
                return EqElevationResult.Failed;
            }

            await process.WaitForExitAsync(ct).ConfigureAwait(false);
            return process.ExitCode == 0 ? EqElevationResult.Succeeded : EqElevationResult.Failed;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            return EqElevationResult.Cancelled;
        }
        catch (OperationCanceledException)
        {
            return EqElevationResult.Cancelled;
        }
    }

    private static string? FindDevDll()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "PewPewBoomBoom.slnx")))
        {
            dir = dir.Parent;
        }

        return dir is null ? null : Path.Combine(dir.FullName, "src", "PewPewBoomBoom.Apo", "target", "release", "pewpewboomboom_apo.dll");
    }
}
