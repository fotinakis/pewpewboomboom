using System.Collections.Immutable;

namespace PewPewBoomBoom.Core;

/// <summary>Matches known games to built-in static EQ presets.</summary>
public static class GamePresetMatcher
{
    private static readonly ImmutableHashSet<string> OverwatchExes =
        ImmutableHashSet.Create(StringComparer.OrdinalIgnoreCase, "overwatch.exe");

    private static readonly ImmutableHashSet<string> BattlefieldExes =
        ImmutableHashSet.Create(
            StringComparer.OrdinalIgnoreCase,
            "bf6.exe",
            "bf6event.exe",
            "battlefield6.exe",
            "bf2042.exe",
            "bfv.exe",
            "bf1.exe",
            "bf4.exe");

    public static string? Match(AudioSession session) => Match(session.AppKey, session.AppPath);

    public static string? Match(string? appKey, string? appPath)
    {
        if ((appKey is not null && OverwatchExes.Contains(appKey))
            || (appPath is not null && appPath.Contains(@"\Overwatch\", StringComparison.OrdinalIgnoreCase)))
        {
            return EqPresets.OverwatchId;
        }

        if ((appKey is not null && BattlefieldExes.Contains(appKey))
            || (appPath is not null && appPath.Contains(@"\Battlefield", StringComparison.OrdinalIgnoreCase)))
        {
            return EqPresets.BattlefieldId;
        }

        return null;
    }
}

/// <summary>Computes the effective static EQ for a render channel, including per-game auto-switching and tilt.</summary>
public static class EqResolver
{
    private const double ActiveGainEpsilon = 1e-4;

    public static ResolvedChannelEq Resolve(
        ChannelId channel,
        ChannelEqSettings settings,
        IEnumerable<AudioSession> channelSessions)
    {
        if (!channel.SupportsEq())
        {
            return InactiveOff();
        }

        var presetId = settings.PresetId;
        string? matchedGameKey = null;
        string? matchedGameName = null;

        if (channel == ChannelId.Game && SelectPrimaryGame(settings, channelSessions) is { } game)
        {
            matchedGameKey = game.AppKey;
            matchedGameName = game.AppName;
            presetId = game.PresetId;
        }

        var (resolvedId, resolvedName, baseBands) = ResolveBase(presetId, settings.CustomBands);
        var tiltBands = settings.Tilt.ToBands();
        var effectiveBands = tiltBands.IsEmpty ? baseBands : baseBands.AddRange(tiltBands);
        var isActive = settings.Enabled && effectiveBands.Any(b => b.Enabled && Math.Abs(b.GainDb) >= ActiveGainEpsilon);
        var preampDb = isActive ? BiquadMath.ComputeAutoPreampDb(effectiveBands) : 0.0;

        return new ResolvedChannelEq(
            isActive,
            resolvedId,
            resolvedName,
            matchedGameKey,
            matchedGameName,
            baseBands,
            effectiveBands,
            preampDb);
    }

    private static ResolvedChannelEq InactiveOff() =>
        new(false, EqPresets.OffId, EqPresets.Off.Name, null, null, EqPresets.Off.Bands, EqPresets.Off.Bands, 0.0);

    private static (string Id, string Name, ImmutableArray<EqBand> Bands) ResolveBase(string presetId, ImmutableArray<EqBand> customBands)
    {
        if (string.Equals(presetId, EqPresets.CustomId, StringComparison.OrdinalIgnoreCase))
        {
            var bands = customBands.IsDefaultOrEmpty ? EqPresets.DefaultCustomBands : customBands;
            return (EqPresets.CustomId, "Custom", bands);
        }

        var preset = EqPresets.Find(presetId) ?? EqPresets.Off;
        return (preset.Id, preset.Name, preset.Bands);
    }

    private static (string AppKey, string AppName, string PresetId)? SelectPrimaryGame(
        ChannelEqSettings settings,
        IEnumerable<AudioSession> channelSessions)
    {
        var apps = channelSessions
            .Where(s => s.AppKey is not null)
            .GroupBy(s => s.AppKey!, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase);

        foreach (var app in apps)
        {
            if (settings.GamePresets.TryGetValue(app.Key, out var userPreset))
            {
                return (app.Key, app.First().AppName, userPreset);
            }
        }

        if (!settings.AutoSwitchGames)
        {
            return null;
        }

        foreach (var app in apps)
        {
            var matched = app.Select(GamePresetMatcher.Match).FirstOrDefault(m => m is not null);
            if (matched is not null)
            {
                return (app.Key, app.First().AppName, matched);
            }
        }

        return null;
    }
}
