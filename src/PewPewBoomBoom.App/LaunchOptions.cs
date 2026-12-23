using System.IO;

namespace PewPewBoomBoom.App;

public enum WindowStart
{
    /// <summary>In front, ready to use.</summary>
    Open,

    /// <summary>On the taskbar, without taking the keyboard from another app.</summary>
    Minimized,

    /// <summary>Only the tray icon.</summary>
    Tray,
}

/// <param name="SettingsPath">Where choices are kept.</param>
/// <param name="Window">How the window opens.</param>
public sealed record LaunchOptions(string SettingsPath, WindowStart Window)
{
    public const string BackgroundArgument = "--background";
    private const string MinimizedArgument = "--minimized";
    private const string SettingsArgument = "--settings";

    public string LogPath => Path.ChangeExtension(SettingsPath, ".log");

    /// <summary>What to start the app with after an update.</summary>
    public static IReadOnlyList<string> ForRestart(IReadOnlyList<string> arguments, WindowStart window)
    {
        var kept = arguments.Where(a => a is not (BackgroundArgument or MinimizedArgument));
        return window switch
        {
            WindowStart.Minimized => [MinimizedArgument, .. kept],
            WindowStart.Tray => [BackgroundArgument, .. kept],
            _ => [.. kept],
        };
    }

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

        var window = arguments.Contains(BackgroundArgument) ? WindowStart.Tray : arguments.Contains(MinimizedArgument) ? WindowStart.Minimized : WindowStart.Open;
        return new LaunchOptions(path, window);
    }
}
