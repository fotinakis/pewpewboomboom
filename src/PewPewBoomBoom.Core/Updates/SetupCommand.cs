namespace PewPewBoomBoom.Core.Updates;

public enum SetupJob
{
    /// <summary>Nothing to set up. The app itself should start.</summary>
    None,

    /// <summary>The user opened a downloaded release.</summary>
    Install,

    /// <summary>The installed app started this newer version to take its place.</summary>
    Update,

    /// <summary>Windows started the installed app to remove it.</summary>
    Uninstall,
}

/// <summary>What a release does when it starts. One program is the app, its installer and its updater.</summary>
/// <param name="AppArguments">What the app is started with afterwards.</param>
/// <param name="OldProcess">For an update, the process that has to end first.</param>
/// <param name="ReadySignal">For an update, the event that tells the old process to end.</param>
public sealed record SetupCommand(SetupJob Job, IReadOnlyList<string> AppArguments, int OldProcess = 0, string ReadySignal = "")
{
    public const string UninstallArgument = "--uninstall";
    private const string UpdateArgument = "--update";

    public static IReadOnlyList<string> ForUpdate(int oldProcess, string readySignal, IReadOnlyList<string> appArguments) =>
        [UpdateArgument, oldProcess.ToString(System.Globalization.CultureInfo.InvariantCulture), readySignal, .. appArguments];

    /// <param name="isInstalled">Whether this program runs from the install folder. Only there it is the app.</param>
    public static SetupCommand Parse(string[] arguments, bool isInstalled) => (isInstalled, arguments) switch
    {
        (true, [UninstallArgument, ..]) => new(SetupJob.Uninstall, []),
        (true, _) => new(SetupJob.None, arguments),
        (false, [UpdateArgument, var process, var signal, .. var rest]) when int.TryParse(process, out var id) => new(SetupJob.Update, rest, id, signal),
        _ => new(SetupJob.Install, arguments),
    };
}
