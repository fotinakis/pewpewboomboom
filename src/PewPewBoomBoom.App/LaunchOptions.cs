using System.IO;

namespace PewPewBoomBoom.App;

/// <param name="SettingsPath">Where choices are kept.</param>
/// <param name="StartInTray">Don't open the window.</param>
public sealed record LaunchOptions(string SettingsPath, bool StartInTray)
{
    public const string BackgroundArgument = "--background";
    private const string SettingsArgument = "--settings";

    public string LogPath => Path.ChangeExtension(SettingsPath, ".log");

    public static LaunchOptions Parse(IReadOnlyList<string> arguments)
    {
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PewPewBoomBoom", "settings.json");
        for (var i = 0; i < arguments.Count - 1; i++)
        {
            if (arguments[i] == SettingsArgument)
            {
                path = Path.GetFullPath(arguments[i + 1]);
            }
        }

        return new LaunchOptions(path, arguments.Contains(BackgroundArgument));
    }
}
