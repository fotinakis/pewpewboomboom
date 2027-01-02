namespace PewPewBoomBoom.Core;

/// <summary>
/// Runs one pass of the mixer: read Windows, let the services decide, carry out the corrections.
/// Not thread-safe: <see cref="MixerHost"/> runs it on one thread.
/// </summary>
public sealed class MixerEngine
{
    private readonly IAudioSystem _audio;
    private readonly IReadOnlyList<IDeviceExtras> _extras;
    private readonly IEqEngine? _eq;
    private readonly IReadOnlySet<string> _companions;
    private readonly CorrectionLimiter _limiter;
    private readonly MicMuteFollower _micMute = new();
    private readonly StuckAppDetector _stuckApps;
    private readonly DialGlide _glide;
    private Pass? _last;

    public MixerEngine(IAudioSystem audio, MixerSettings settings, IEnumerable<IDeviceExtras>? extras = null, TimeProvider? time = null, IEqEngine? eq = null)
    {
        _audio = audio;
        Settings = settings;
        _extras = [.. extras ?? []];
        _eq = eq;
        _companions = _extras.SelectMany(e => e.CompanionProcesses).ToHashSet(StringComparer.OrdinalIgnoreCase);
        time ??= TimeProvider.System;
        _limiter = new CorrectionLimiter(time);
        _stuckApps = new StuckAppDetector(time);
        _glide = new DialGlide(time);
    }

    public MixerSettings Settings { get; private set; }

    /// <summary>True when the last <see cref="Reconcile"/> moved sound, so new streams may be about to open.</summary>
    public bool MovedSound { get; private set; }

    /// <summary>True while volumes are on their way to the dial's last reading, so <see cref="FollowDial"/> should run again soon.</summary>
    public bool IsGliding => _glide.IsMoving;

    /// <summary>Applies a user's change. It takes effect at the next <see cref="Reconcile"/>.</summary>
    public void Edit(Func<MixerSettings, MixerSettings> change)
    {
        Settings = change(Settings);
        _limiter.Reset();
    }

    public MixerView Reconcile()
    {
        _last = null;
        var snapshot = _audio.Capture();
        var extras = ReadExtras();
        var managed = AppSessions.Managed(snapshot, _companions);

        Settings = DeviceCatalog.Sync(Settings, snapshot);
        var available = DeviceAvailability.Find(snapshot, extras);
        var targets = TargetSelector.Select(Settings, available);
        Settings = StartingLevels.Initialize(Settings, snapshot with { Sessions = managed }, targets);

        Settings = _micMute.Follow(Settings, snapshot.Devices.FirstOrDefault(d => d.Id == targets[ChannelId.Mic]));

        var apps = AppSessions.ByApp(managed);
        var sorted = AppSorter.Sort(Settings, apps);

        MovedSound = false;
        var corrections = CorrectionPlanner.Plan(snapshot, managed, sorted, targets, _glide.Follow(DeviceAvailability.ActiveDial(extras)));
        foreach (var correction in corrections)
        {
            Apply(correction);
        }

        // Without routing, no app can be moved and a restart wouldn't help.
        var stuck = snapshot.ProcessDevices is null ? new HashSet<string>() : _stuckApps.Update(apps, sorted, targets);

        var resolvedEq = Channels.All
            .Where(id => id.SupportsEq())
            .ToDictionary(
                id => id,
                id => EqResolver.Resolve(id, sorted[id].Eq, apps.Where(g => sorted.ChannelFor(g.Key) == id).SelectMany(g => g)));
        var appChannels = apps.ToDictionary(g => g.Key, g => sorted.ChannelFor(g.Key), StringComparer.OrdinalIgnoreCase);
        _eq?.Sync(resolvedEq, targets, appChannels);

        var view = MixerViewBuilder.Build(
            sorted,
            snapshot.Devices,
            available,
            targets,
            extras,
            apps,
            stuck,
            snapshot.ProcessDevices is not null,
            _eq?.Status.Status ?? EqSystemStatus.Disabled,
            resolvedEq);
        _last = new Pass(Settings, sorted, extras, AfterLevels(managed, corrections.OfType<SetSessionLevel>()), targets, view);
        return view;
    }

    /// <summary>
    /// Applies the next step of a moved dial to the sessions found by the last <see cref="Reconcile"/>. Reading all of
    /// Windows audio takes too long to repeat for every step of a turning dial.
    /// </summary>
    /// <returns>Null when more than the dial changed, so a <see cref="Reconcile"/> is needed.</returns>
    public MixerView? FollowDial()
    {
        var extras = ReadExtras();
        if (_last is not { } last
            || !ReferenceEquals(last.Settings, Settings)
            || !extras.Select(WithoutDial).SequenceEqual(last.Extras.Select(WithoutDial)))
        {
            return null;
        }

        MovedSound = false;
        List<SetSessionLevel> levels = [.. CorrectionPlanner.SessionLevels(last.Sessions, last.Sorted, last.Targets, _glide.Follow(DeviceAvailability.ActiveDial(extras)))];
        foreach (var level in levels)
        {
            Apply(level);
        }

        var view = last.View with { Balance = MixerViewBuilder.Balance(extras) };
        _last = last with { Extras = extras, Sessions = AfterLevels(last.Sessions, levels), View = view };
        return view;
    }

    private List<DeviceExtraState> ReadExtras() => [.. _extras.SelectMany(e => e.States)];

    private static DeviceExtraState WithoutDial(DeviceExtraState state) => state with { Dial = null };

    private static List<AudioSession> AfterLevels(IEnumerable<AudioSession> sessions, IEnumerable<SetSessionLevel> levels)
    {
        var changed = levels.ToDictionary(l => l.SessionId, l => l.Level);
        return [.. sessions.Select(s => changed.TryGetValue(s.InstanceId, out var level) ? s with { Volume = level.Volume, IsMuted = level.Muted } : s)];
    }

    private void Apply(Correction correction)
    {
        // Session levels are cheap and must always be right. The rest can start a tug-of-war with another program.
        if (correction is SetSessionLevel session)
        {
            _audio.SetSessionVolume(session.SessionId, session.Level.Volume, session.Level.Muted);
            return;
        }

        if (!_limiter.TryCorrect(correction.Key))
        {
            return;
        }

        switch (correction)
        {
            case SetDeviceLevel level:
                _audio.SetDeviceVolume(level.DeviceId, level.Level.Volume, level.Level.Muted);
                break;
            case SetDefaultDevice device:
                _audio.SetDefaultDevice(device.DeviceId);
                MovedSound |= device.Flow == DeviceFlow.Render;
                break;
            case SetProcessDevice route:
                _audio.SetProcessDevice(route.ProcessId, route.DeviceId);
                MovedSound = true;
                break;
        }
    }

    /// <summary>What the last pass found and did.</summary>
    /// <param name="Sorted">The settings with a channel for each app the user hasn't placed.</param>
    private sealed record Pass(
        MixerSettings Settings,
        MixerSettings Sorted,
        IReadOnlyList<DeviceExtraState> Extras,
        IReadOnlyList<AudioSession> Sessions,
        IReadOnlyDictionary<ChannelId, string?> Targets,
        MixerView View);
}
