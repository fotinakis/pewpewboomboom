using System.Diagnostics;
using System.IO;
using PewPewBoomBoom.Updates;

namespace PewPewBoomBoom.App.Setup;

/// <summary>Removes the installed app. The user's settings stay.</summary>
public sealed class Uninstaller(InstallFolder folder, AppRegistration registration, IStartupRegistration startup)
{
    public void Run()
    {
        startup.IsEnabled = false;
        folder.CleanUp();
        folder.DropPrevious();
        var licenses = Licenses.FolderFor(folder.App);
        try
        {
            Directory.Delete(licenses, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Missing or in use. The app still goes.
        }

        // Last, so that the user can try again if anything before it fails.
        registration.Remove();
        DeleteAfterExit(folder.App).Dispose();
    }

    /// <summary>
    /// A running program can't delete itself, so Windows' command prompt does it, trying for half a minute. The folder only
    /// goes when it is empty, so files that aren't the app's are safe.
    /// </summary>
    public static Process DeleteAfterExit(string app)
    {
        const string Command = "/d /q /v:off /c \"for /l %i in (1,1,30) do @if exist \"%PPBB_APP%\" (del /f /q \"%PPBB_APP%\" & if exist \"%PPBB_APP%\" (ping -n 2 127.0.0.1 >nul) else (rd \"%PPBB_FOLDER%\"))\"";
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), Command)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Environment.SystemDirectory,
        };

        // Passed as variables, so that no character in the path can end up as part of the command.
        start.Environment["PPBB_APP"] = app;
        start.Environment["PPBB_FOLDER"] = Path.GetDirectoryName(app);
        return Process.Start(start)!;
    }
}
