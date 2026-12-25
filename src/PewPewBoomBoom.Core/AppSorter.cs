using System.Collections.Immutable;

namespace PewPewBoomBoom.Core;

/// <summary>Finds a channel for apps the user hasn't placed: games play in Game, voice apps in Chat.</summary>
public static class AppSorter
{
    private static readonly ImmutableHashSet<string> VoiceApps =
    [
        "discord.exe", "discordptb.exe", "discordcanary.exe",
        "teamspeak.exe", "ts3client_win64.exe", "ts3client_win32.exe",
        "mumble.exe",
    ];

    /// <summary>Folders that stores install games into, on any drive.</summary>
    private static readonly ImmutableArray<string> GameFolders =
    [
        @"\steamapps\common\",
        @"\Epic Games\",
        @"\GOG Games\", @"\GOG Galaxy\Games\",
        @"\Ubisoft Game Launcher\games\",
        @"\EA Games\",
        @"\XboxGames\",
        @"\Riot Games\",
        @"\_retail_\", // Battle.net
    ];

    /// <summary>Launchers that sit among their own games.</summary>
    private static readonly ImmutableArray<string> LauncherFolders = [@"\Epic Games\Launcher\", @"\Riot Games\Riot Client\"];

    /// <summary>
    /// Adds a pin for each running app that belongs in Game or Chat. An app the user has placed, even on Master, keeps
    /// its place. The added pins are not the user's choices, so they must not be saved.
    /// </summary>
    public static MixerSettings Sort(MixerSettings settings, ILookup<string, AudioSession> apps)
    {
        List<KeyValuePair<string, PinnedApp>> pins =
        [
            .. from app in apps
               where !settings.Pins.ContainsKey(app.Key)
               let channel = ChannelFor(app)
               where channel != ChannelId.Master
               select KeyValuePair.Create(app.Key, new PinnedApp(app.First().AppName, channel)),
        ];
        return pins.Count == 0 ? settings : settings with { Pins = settings.Pins.AddRange(pins) };
    }

    private static ChannelId ChannelFor(IGrouping<string, AudioSession> app) =>
        VoiceApps.Contains(app.Key) ? ChannelId.Chat
        : app.Any(s => s.AppPath is { } path && IsGame(path)) ? ChannelId.Game
        : ChannelId.Master;

    private static bool IsGame(string path) => IsUnder(path, GameFolders) && !IsUnder(path, LauncherFolders);

    private static bool IsUnder(string path, ImmutableArray<string> folders) =>
        folders.Any(folder => path.Contains(folder, StringComparison.OrdinalIgnoreCase));
}
