using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;

namespace PewPewBoomBoom.App;

public enum WindowStart
{
    /// <summary>In front, ready to use.</summary>
    Open,

    /// <summary>Open, but behind the window in use.</summary>
    Behind,

    /// <summary>On the taskbar, without taking the keyboard from another app.</summary>
    Minimized,

    /// <summary>Only the tray icon.</summary>
    Tray,
}

/// <param name="SettingsPath">Where choices are kept.</param>
/// <param name="Window">How the window opens.</param>
/// <param name="StartedSignal">The event that tells setup that the app works, or null when setup didn't start it.</param>
/// <param name="UpdateFailed">Whether the app is back because an update didn't work.</param>
/// <param name="FrontAfter">The window that Windows brought to the front when the version from before closed, or null when the user opened the app.</param>
public sealed record LaunchOptions(string SettingsPath, WindowStart Window, string? StartedSignal = null, bool UpdateFailed = false, nint? FrontAfter = null)
{
    public const string StartedArgument = "--started";
    public const string UpdateFailedArgument = "--update-failed";
    public const string BackgroundArgument = "--background";
    private const string MinimizedArgument = "--minimized";
    private const string BehindArgument = "--behind";
    private const string FrontAfterArgument = "--front-after";
    private const string SettingsArgument = "--settings";

    public string LogPath => Path.ChangeExtension(SettingsPath, ".log");

    /// <summary>Where the window's place is kept.</summary>
    public string WindowPath => Path.ChangeExtension(SettingsPath, ".window.json");

    /// <summary>How to open the window now. An update takes a moment, and by then the user may be in another app or a game.</summary>
    public WindowStart WindowFor(nint front, bool isFullScreenInUse) =>
        Window == WindowStart.Open && FrontAfter is { } expected && (isFullScreenInUse || (front != 0 && front != expected)) ? WindowStart.Behind : Window;

    /// <summary>What to start the app with after an update.</summary>
    /// <param name="window">How the window of the version from before looked.</param>
    /// <param name="front">The window in front now that it has closed.</param>
    public static IReadOnlyList<string> ForRestart(IReadOnlyList<string> arguments, WindowStart window, nint front)
    {
        var kept = WithFullPaths(arguments)
            .Where((a, i) => a is not (BackgroundArgument or MinimizedArgument or BehindArgument or UpdateFailedArgument or StartedArgument or FrontAfterArgument)
                && (i == 0 || arguments[i - 1] is not (StartedArgument or FrontAfterArgument)))
            .ToArray();
        return window switch
        {
            WindowStart.Minimized => [MinimizedArgument, .. kept],
            WindowStart.Tray => [BackgroundArgument, .. kept],

            // Versions that don't know the first argument follow the second, which keeps them out of the way too.
            WindowStart.Behind => [BehindArgument, MinimizedArgument, .. kept],
            _ => [FrontAfterArgument, front.ToString(CultureInfo.InvariantCulture), .. kept],
        };
    }

    /// <summary>The same arguments for a program that starts in another folder.</summary>
    public static IReadOnlyList<string> WithFullPaths(IReadOnlyList<string> arguments) =>
        [.. arguments.Select((a, i) => i > 0 && arguments[i - 1] == SettingsArgument && TryFullPath(a, out var full) ? full : a)];

    public static LaunchOptions Parse(IReadOnlyList<string> arguments)
    {
        string? started = null;
        nint? frontAfter = null;
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PewPewBoomBoom", "settings.json");
        for (var i = 0; i < arguments.Count - 1; i++)
        {
            if (arguments[i] == SettingsArgument && TryFullPath(arguments[i + 1], out var parsed))
            {
                path = parsed;
            }
            else if (arguments[i] == StartedArgument)
            {
                started = arguments[i + 1];
            }
            else if (arguments[i] == FrontAfterArgument && nint.TryParse(arguments[i + 1], CultureInfo.InvariantCulture, out var front))
            {
                frontAfter = front;
            }
        }

        var window = arguments.Contains(BackgroundArgument) ? WindowStart.Tray
            : arguments.Contains(BehindArgument) ? WindowStart.Behind
            : arguments.Contains(MinimizedArgument) ? WindowStart.Minimized
            : WindowStart.Open;
        return new LaunchOptions(path, window, started, arguments.Contains(UpdateFailedArgument), frontAfter);
    }

    private static bool TryFullPath(string candidate, [NotNullWhen(true)] out string? fullPath)
    {
        fullPath = null;
        if (string.IsNullOrWhiteSpace(candidate))
        {
            return false;
        }

        try
        {
            fullPath = Path.GetFullPath(candidate);
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}
