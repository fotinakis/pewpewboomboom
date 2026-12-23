namespace PewPewBoomBoom.Core;

/// <summary>
/// Sets levels the first time the app runs, no louder than what is playing. Devices can sit at very different
/// levels, for example another mixer's virtual output at 40% in front of headphones at 100%.
/// </summary>
public static class StartingLevels
{
    private const double Loudest = 0.5;
    private const double Quietest = 0.05;

    public static MixerSettings Initialize(MixerSettings settings, AudioSnapshot snapshot, IReadOnlyDictionary<ChannelId, string?> targets)
    {
        var devices = snapshot.Devices.ToDictionary(d => d.Id);
        if (settings.LevelsInitialized || targets[ChannelId.Master] is not { } targetId || !devices.TryGetValue(targetId, out var target))
        {
            return settings;
        }

        double Match(string? sourceId, double volume) => sourceId is not null && devices.TryGetValue(sourceId, out var source)
            ? volume * Math.Pow(10, (source.VolumeDb - target.VolumeDb) / 20)
            : Loudest;

        var playing = snapshot.Sessions
            .Where(s => s.IsPlaying && devices.TryGetValue(s.DeviceId, out var d) && d.Flow == DeviceFlow.Render)
            .Select(s => Match(s.DeviceId, s.Volume))
            .DefaultIfEmpty(Match(snapshot.DefaultRenderIds.Count > 0 ? snapshot.DefaultRenderIds[0] : null, 1))
            .Min();
        var result = SettingsEditor.SetVolume(settings, ChannelId.Master, Math.Round(Math.Clamp(playing, Quietest, Loudest), 2));

        if (targets[ChannelId.Mic] is { } micId && devices.TryGetValue(micId, out var mic))
        {
            result = result.With(ChannelId.Mic, c => c with { Volume = Math.Round(mic.Volume, 2), Muted = mic.IsMuted });
        }

        return result with { LevelsInitialized = true };
    }
}
