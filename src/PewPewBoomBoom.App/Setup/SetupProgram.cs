using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using PewPewBoomBoom.Core.Updates;
using PewPewBoomBoom.Updates;
using PewPewBoomBoom.Windows.Equalizer;

namespace PewPewBoomBoom.App.Setup;

/// <summary>Installs, updates and removes the app. A release does this whenever it isn't running as the installed app.</summary>
public sealed class SetupProgram(AppIdentity identity, string program)
{
    private static readonly TimeSpan OldAppPatience = TimeSpan.FromSeconds(60);

    private readonly ErrorLog _log = new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), identity.Id, "setup.log"));

    public bool IsInstalled { get; } =
        identity.IsRelease && string.Equals(Path.GetFullPath(program), Path.GetFullPath(Path.Combine(identity.InstallPath, $"{identity.Id}.exe")), StringComparison.OrdinalIgnoreCase);

    public static SetupProgram ForThisApp() => new(AppIdentity.Current, Environment.ProcessPath!);

    public void Log(Exception exception) => _log.Write(exception);

    /// <returns>The exit code, or null when the app itself should start.</returns>
    public int? Run(string[] arguments)
    {
        if (!identity.IsRelease)
        {
            return null;
        }

        var command = SetupCommand.Parse([.. LaunchOptions.WithFullPaths(arguments)], IsInstalled);
        switch (command.Job)
        {
            case SetupJob.Install:
                var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/PewPewBoomBoom;component/Theme.xaml", UriKind.Relative) });
                app.Run(new SetupWindow(identity.Version, () => Alone(runner => runner.Install(command.AppArguments))));
                return 0;
            case SetupJob.Update:
                var result = Alone(runner => runner.Update(() => WaitForOld(command)));
                if (result == SetupResult.FailedAndClosed)
                {
                    MessageBox.Show("Update failed", identity.Id);
                }

                return result == SetupResult.Done ? 0 : 1;
            case SetupJob.Uninstall:
                return Uninstall() ? 0 : 1;
            default:
                return null;
        }
    }

    /// <summary>Removes earlier downloads. Skipped while setup is at work.</summary>
    public void CleanUp() => WhenIdle(folder => folder.CleanUp());

    /// <summary>Forgets the version from before the update. Only for when this one has proved that it works.</summary>
    public void DropPrevious() => WhenIdle(folder => folder.DropPrevious());

    private void WhenIdle(Action<InstallFolder> work)
    {
        using var setup = SetupLock.TryTake(identity.Id, TimeSpan.Zero);
        if (setup is not null)
        {
            using var folder = Folder();
            work(folder);
        }
    }

    public InstallFolder Folder() => new(identity.InstallPath, identity.Id, program);

    private SetupResult Alone(Func<SetupRunner, SetupResult> work)
    {
        using var setup = SetupLock.TryTake(identity.Id, TimeSpan.FromSeconds(5));
        if (setup is null)
        {
            _log.Write(new InvalidOperationException("Another setup is running."));
            return SetupResult.Failed;
        }

        using var folder = Folder();
        var host = new SetupHost(identity.Id, folder.App, new AppRegistration(identity.Id, folder.App));
        return work(new SetupRunner(folder, host, identity.Version, LaunchOptions.UpdateFailedArgument, _log.Write));
    }

    /// <returns>What to start the new version with, or null when the old one is still open.</returns>
    private static IReadOnlyList<string>? WaitForOld(SetupCommand command)
    {
        // Opened before the signal, so the number can't have been given to another process.
        using var old = Process.GetProcessById(command.OldProcess);
        _ = old.Handle;
        var window = WindowPlacement.Of(old, MainWindow.FixedTitle);
        SignaledProcess.Confirm(command.ReadySignal);
        return old.WaitForExit(OldAppPatience) ? LaunchOptions.ForRestart(command.AppArguments, window, WindowPlacement.Front) : null;
    }

    private bool Uninstall()
    {
        var problem = "Uninstall failed";
        try
        {
            using var setup = SetupLock.TryTake(identity.Id, TimeSpan.FromSeconds(5));
            using var folder = Folder();
            if (setup is not null && SingleInstance.Stop(identity.Id, TimeSpan.FromSeconds(15)))
            {
                // Has to go first, because only the app can remove it. If the user says no to Windows, everything stays.
                if (EqInstaller.InstalledVersion(Registry.LocalMachine) is not null && EqSetup.Remove() is not EqSetupResult.Done and var result)
                {
                    if (result == EqSetupResult.Failed)
                    {
                        MessageBox.Show(problem, identity.Id);
                    }

                    return false;
                }

                new Uninstaller(folder, new AppRegistration(identity.Id, folder.App), new StartupRegistration(folder.App, identity.Id)).Run();
                return true;
            }

            problem = SetupWindow.Describe(SetupResult.AppStillRunning);
        }
        catch (Exception exception)
        {
            _log.Write(exception);
        }

        MessageBox.Show(problem, identity.Id);
        return false;
    }
}

/// <summary>Lets one setup work at a time.</summary>
public sealed class SetupLock : IDisposable
{
    // A semaphore, because the work moves between threads. Windows removes it when its last user ends, even in a crash.
    private readonly Semaphore _semaphore;

    private SetupLock(Semaphore semaphore) => _semaphore = semaphore;

    public static SetupLock? TryTake(string id, TimeSpan patience)
    {
        try
        {
            var semaphore = new Semaphore(1, 1, $@"Local\{id}.setup");
            if (semaphore.WaitOne(patience))
            {
                return new SetupLock(semaphore);
            }

            semaphore.Dispose();
        }
        catch (UnauthorizedAccessException)
        {
            // Held by a setup that runs as administrator.
        }

        return null;
    }

    public void Dispose()
    {
        _semaphore.Release();
        _semaphore.Dispose();
    }
}
