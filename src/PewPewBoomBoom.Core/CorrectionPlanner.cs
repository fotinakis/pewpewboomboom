namespace PewPewBoomBoom.Core;

/// <summary>Compares Windows with what the user chose and lists what to change.</summary>
public static class CorrectionPlanner
{
    /// <returns>Levels come first, so an app is already at the right volume when it reaches a new device.</returns>
    public static IReadOnlyList<Correction> Plan(
        AudioSnapshot snapshot,
        IReadOnlyList<AudioSession> managed,
        MixerSettings settings,
        IReadOnlyDictionary<ChannelId, string?> targets,
        BalanceDial? dial) =>
        [
            .. SessionLevels(managed, settings, targets, dial),
            .. Mic(snapshot, settings, targets[ChannelId.Mic]),
            .. Default(DeviceFlow.Render, snapshot.DefaultRenderIds, targets[ChannelId.Master]),
            .. Routes(snapshot, managed, settings, targets),
        ];

    public static IEnumerable<SetSessionLevel> SessionLevels(
        IReadOnlyList<AudioSession> managed, MixerSettings settings, IReadOnlyDictionary<ChannelId, string?> targets, BalanceDial? dial)
    {
        foreach (var session in managed)
        {
            var channel = settings.ChannelFor(session.AppKey);
            var level = LevelCalculator.ForApps(settings, channel, targets[channel] is not null, dial);
            // A glide's last small step to silence counts, because a very quiet app can still be heard.
            if (!level.Matches(session.Volume, session.IsMuted) || (level.Volume == 0 && session.Volume > 0))
            {
                yield return new SetSessionLevel(session.InstanceId, level);
            }
        }
    }

    private static IEnumerable<Correction> Mic(AudioSnapshot snapshot, MixerSettings settings, string? targetId)
    {
        // With every mic off, the one Windows is using is silenced instead.
        var deviceId = targetId ?? (snapshot.DefaultCaptureIds.Count > 0 ? snapshot.DefaultCaptureIds[0] : null);
        var level = LevelCalculator.ForMic(settings, targetId is not null);
        if (snapshot.Devices.FirstOrDefault(d => d.Id == deviceId && d.IsActive) is { } mic && !level.Matches(mic.Volume, mic.IsMuted))
        {
            yield return new SetDeviceLevel(mic.Id, level);
        }

        foreach (var correction in Default(DeviceFlow.Capture, snapshot.DefaultCaptureIds, targetId))
        {
            yield return correction;
        }
    }

    private static IEnumerable<Correction> Default(DeviceFlow flow, IReadOnlyList<string?> current, string? targetId)
    {
        if (targetId is not null && current.Any(id => id != targetId))
        {
            yield return new SetDefaultDevice(flow, targetId);
        }
    }

    private static IEnumerable<Correction> Routes(
        AudioSnapshot snapshot, IReadOnlyList<AudioSession> managed, MixerSettings settings, IReadOnlyDictionary<ChannelId, string?> targets)
    {
        if (snapshot.ProcessDevices is not { } current)
        {
            yield break;
        }

        foreach (var app in AppSessions.ByApp(managed))
        {
            // Master is the Windows default, so its apps follow that. A silent channel's apps are muted where they are.
            var channel = settings.ChannelFor(app.Key);
            var target = channel == ChannelId.Master ? null : targets[channel];
            if (channel != ChannelId.Master && target is null)
            {
                continue;
            }

            foreach (var processId in app.Select(s => s.ProcessId).Distinct())
            {
                if (current.TryGetValue(processId, out var device) && device != target)
                {
                    yield return new SetProcessDevice(processId, target);
                }
            }
        }
    }
}
