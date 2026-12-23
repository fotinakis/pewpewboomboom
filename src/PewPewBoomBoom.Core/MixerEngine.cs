namespace PewPewBoomBoom.Core;

/// <summary>
/// Runs one pass of the mixer: read Windows, let the services decide, carry out the corrections.
/// Not thread-safe: <see cref="MixerHost"/> runs it on one thread.
/// </summary>
public sealed class MixerEngine
{
    private readonly IAudioSystem _audio;
    private readonly IReadOnlyList<IDeviceExtras> _extras;
    private readonly IReadOnlySet<string> _companions;
    private readonly CorrectionLimiter _limiter;
    private readonly MicMuteFollower _micMute = new();
    private readonly StuckAppDetector _stuckApps;

    public MixerEngine(IAudioSystem audio, MixerSettings settings, IEnumerable<IDeviceExtras>? extras = null, TimeProvider? time = null)
    {
        _audio = audio;
        Settings = settings;
        _extras = [.. extras ?? []];
        _companions = _extras.SelectMany(e => e.CompanionProcesses).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _limiter = new CorrectionLimiter(time ?? TimeProvider.System);
        _stuckApps = new StuckAppDetector(time ?? TimeProvider.System);
    }

    public MixerSettings Settings { get; private set; }

    /// <summary>True when the last <see cref="Reconcile"/> moved sound, so new streams may be about to open.</summary>
    public bool MovedSound { get; private set; }

    /// <summary>Applies a user's change. It takes effect at the next <see cref="Reconcile"/>.</summary>
    public void Edit(Func<MixerSettings, MixerSettings> change)
    {
        Settings = change(Settings);
        _limiter.Reset();
    }

    public MixerView Reconcile()
    {
        var snapshot = _audio.Capture();
        List<DeviceExtraState> extras = [.. _extras.SelectMany(e => e.States)];
        var managed = AppSessions.Managed(snapshot, _companions);

        Settings = DeviceCatalog.Sync(Settings, snapshot);
        var available = DeviceAvailability.Find(snapshot, extras);
        var targets = TargetSelector.Select(Settings, available);
        Settings = StartingLevels.Initialize(Settings, snapshot with { Sessions = managed }, targets);

        Settings = _micMute.Follow(Settings, snapshot.Devices.FirstOrDefault(d => d.Id == targets[ChannelId.Mic]));

        MovedSound = false;
        foreach (var correction in CorrectionPlanner.Plan(snapshot, managed, Settings, targets, DeviceAvailability.ActiveDial(extras)))
        {
            Apply(correction);
        }

        var apps = AppSessions.ByApp(managed);

        // Without routing, no app can be moved and a restart wouldn't help.
        var stuck = snapshot.ProcessDevices is null ? new HashSet<string>() : _stuckApps.Update(apps, Settings, targets);
        return MixerViewBuilder.Build(Settings, available, targets, extras, apps, stuck, snapshot.ProcessDevices is not null);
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
}
