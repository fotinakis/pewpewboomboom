namespace PewPewBoomBoom.Core.Updates;

/// <summary>The folder with the installed app. The app's file is always one complete version, old or new.</summary>
public interface IInstallFolder
{
    /// <summary>The newest version that is known to work, so not one whose installation was interrupted.</summary>
    /// <returns>Null when nothing is installed.</returns>
    Version? InstalledVersion { get; }

    /// <summary>Puts a verified copy of the new version next to the installed one, which stays in use.</summary>
    void Stage();

    /// <summary>Puts the staged version in place in one step, and keeps the old one.</summary>
    void Swap();

    /// <summary>Puts the kept version back in one step. Without one, removes the app.</summary>
    void Restore();

    /// <summary>Forgets the kept version. Only for when the installed one is known to work.</summary>
    void DropPrevious();

    /// <summary>Removes downloads and staged files. Leaves what is in use.</summary>
    void CleanUp();
}

/// <summary>The rest of Windows, as far as setup needs it.</summary>
public interface ISetupHost
{
    /// <summary>Asks an open copy of the app to quit.</summary>
    /// <returns>Whether no copy is open any more.</returns>
    bool StopRunningApp();

    /// <summary>Starts the installed app and waits until it says that it works. Ends it when it doesn't.</summary>
    bool StartAndConfirm(IReadOnlyList<string> arguments);

    void Start(IReadOnlyList<string> arguments);

    /// <summary>Tells Windows about the installed app.</summary>
    /// <param name="addShortcut">False for an update, which leaves the Start menu as the user arranged it.</param>
    void Register(Version version, bool addShortcut);
}

public enum SetupResult
{
    Done,
    NewerInstalled,
    AppStillRunning,

    /// <summary>The version from before is open.</summary>
    Failed,

    /// <summary>No version is open, so nothing else tells the user.</summary>
    FailedAndClosed,
}

/// <summary>
/// Installs this version. The installed one keeps working until this one has proved that it starts, and comes back when
/// it doesn't.
/// </summary>
/// <param name="failedArgument">Tells the old version that it is back because of a failed update.</param>
public sealed class SetupRunner(IInstallFolder folder, ISetupHost host, Version version, string failedArgument, Action<Exception> failed)
{
    /// <summary>
    /// How long a newly installed version must run without an unhandled error before the previous copy is removed.
    /// Setup confirms startup first, and the new version deletes the previous copy after this window.
    /// </summary>
    public static readonly TimeSpan ProofTime = TimeSpan.FromSeconds(10);

    /// <summary>Installs because the user asked for it. The same version may be installed again, to repair it.</summary>
    public SetupResult Install(IReadOnlyList<string> arguments) => Run(() =>
    {
        if (folder.InstalledVersion > version)
        {
            return SetupResult.NewerInstalled;
        }

        folder.Stage();
        return host.StopRunningApp() ? Replace(arguments, addShortcut: true) : SetupResult.AppStillRunning;
    });

    /// <summary>Takes the place of the version that started this one.</summary>
    /// <param name="waitForOld">Says that this version is ready, and waits for the old one to end. Returns the app's arguments, or null when it didn't end.</param>
    public SetupResult Update(Func<IReadOnlyList<string>?> waitForOld) => Run(() =>
    {
        if (folder.InstalledVersion is not { } installed || installed >= version)
        {
            return SetupResult.NewerInstalled;
        }

        folder.Stage();
        return waitForOld() is { } arguments ? Replace(arguments, addShortcut: false) : SetupResult.FailedAndClosed;
    });

    private SetupResult Run(Func<SetupResult> work)
    {
        try
        {
            return work();
        }
        catch (Exception exception)
        {
            failed(exception);
            return SetupResult.Failed;
        }
        finally
        {
            folder.CleanUp();
        }
    }

    private SetupResult Replace(IReadOnlyList<string> arguments, bool addShortcut)
    {
        var hasOld = folder.InstalledVersion is not null;
        if (!Try(folder.Swap))
        {
            return StartOld();
        }

        var works = false;
        if (!Try(() => works = host.StartAndConfirm(arguments)) || !works)
        {
            failed(new InvalidOperationException($"Version {version} didn't start."));
            Try(folder.Restore);
            return StartOld();
        }

        // The newly started version drops the previous copy only after it proves itself.
        // The app works even when this fails. Installing again repairs its entries.
        Try(() => host.Register(version, addShortcut));
        return SetupResult.Done;

        SetupResult StartOld() => hasOld && Try(() => host.Start([failedArgument, .. arguments])) ? SetupResult.Failed : SetupResult.FailedAndClosed;
    }

    private bool Try(Action work)
    {
        try
        {
            work();
            return true;
        }
        catch (Exception exception)
        {
            failed(exception);
            return false;
        }
    }
}
