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
/// <param name="StartedSignal">The event that tells setup that the app works, or null when setup didn't start it.</param>
/// <param name="UpdateFailed">Whether the app is back because an update didn't work.</param>
public sealed record LaunchOptions(string SettingsPath, WindowStart Window, string? StartedSignal = null, bool UpdateFailed = false)
{
    public const string StartedArgument = "--started";
    public const string UpdateFailedArgument = "--update-failed";
    public const string BackgroundArgument = "--background";
    private const string MinimizedArgument = "--minimized";
    private const string SettingsArgument = "--settings";

    public string LogPath => Path.ChangeExtension(SettingsPath, ".log");

    /// <summary>What to start the app with after an update.</summary>
    public static IReadOnlyList<string> ForRestart(IReadOnlyList<string> arguments, WindowStart window)
    {
        var kept = WithFullPaths(arguments)
            .Where((a, i) => a is not (BackgroundArgument or MinimizedArgument or UpdateFailedArgument or StartedArgument) && (i == 0 || arguments[i - 1] != StartedArgument))
            .ToArray();
        return window switch
        {
            WindowStart.Minimized => [MinimizedArgument, .. kept],
            WindowStart.Tray => [BackgroundArgument, .. kept],
            _ => [.. kept],
        };
    }

    /// <summary>The same arguments for a program that starts in another folder.</summary>
    public static IReadOnlyList<string> WithFullPaths(IReadOnlyList<string> arguments) =>
        [.. arguments.Select((a, i) => i > 0 && arguments[i - 1] == SettingsArgument ? Path.GetFullPath(a) : a)];

    public static LaunchOptions Parse(IReadOnlyList<string> arguments)
    {
        string? started = null;
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PewPewBoomBoom", "settings.json");
        for (var i = 0; i < arguments.Count - 1; i++)
        {
            if (arguments[i] == SettingsArgument)
            {
                path = Path.GetFullPath(arguments[i + 1]);
            }
            else if (arguments[i] == StartedArgument)
            {
                started = arguments[i + 1];
            }
        }

        var window = arguments.Contains(BackgroundArgument) ? WindowStart.Tray : arguments.Contains(MinimizedArgument) ? WindowStart.Minimized : WindowStart.Open;
        return new LaunchOptions(path, window, started, arguments.Contains(UpdateFailedArgument));
    }
}
