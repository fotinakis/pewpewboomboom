namespace PewPewBoomBoom.Core;

/// <summary>Turns settings and the state of Windows into what the screen shows.</summary>
public static class MixerViewBuilder
{
    public static MixerView Build(
        MixerSettings settings,
        IReadOnlyCollection<AudioDevice> devices,
        IReadOnlySet<string> availableIds,
        IReadOnlyDictionary<ChannelId, string?> targets,
        IReadOnlyCollection<DeviceExtraState> extras,
        ILookup<string, AudioSession> runningApps,
        IReadOnlySet<string> stuckApps,
        bool routingAvailable)
    {
        var names = new[] { DeviceFlow.Render, DeviceFlow.Capture }.ToDictionary(
            flow => flow,
            flow => DeviceNames.Unique(Channels.All.Where(c => c.Flow() == flow).SelectMany(c => settings[c].Devices)));
        var apps = Apps(settings, runningApps, stuckApps).ToLookup(a => settings.ChannelFor(a.Key));

        return new MixerView(
            [.. Channels.All.Select(id => new ChannelView(
                id,
                settings[id].Volume,
                settings[id].Muted,
                [.. settings[id].Devices.Select(d => new DeviceView(
                    d.Id, names[id.Flow()][d.Id], d.FullName, d.Enabled, d.Hidden, availableIds.Contains(d.Id), d.Id == targets[id]))],
                ChannelViewEditor.InOrder(apps[id])))],
            Balance(extras),
            Battery(settings, devices, names, extras),
            settings.ShowAux,
            routingAvailable);
    }

    /// <summary>Running apps, and pinned ones that aren't running. Master lists only what is running.</summary>
    private static IEnumerable<AppView> Apps(MixerSettings settings, ILookup<string, AudioSession> running, IReadOnlySet<string> stuck) =>
        running.Select(app => new AppView(app.Key, app.First().AppName, true, stuck.Contains(app.Key)))
            .Concat(settings.Pins.Where(p => p.Value.Channel != ChannelId.Master && !running.Contains(p.Key)).Select(p => new AppView(p.Key, p.Value.Name, false, false)));

    private static BatteryView? Battery(
        MixerSettings settings,
        IReadOnlyCollection<AudioDevice> devices,
        Dictionary<DeviceFlow, IReadOnlyDictionary<string, string>> names,
        IReadOnlyCollection<DeviceExtraState> extras)
    {
        foreach (var extra in extras.Where(e => e.IsPoweredOn != false))
        {
            var parts = devices.Where(d => d.IsActive && d.ContainerId == extra.ContainerId).Select(d => d.Id).ToHashSet();
            var name = Channels.All
                .SelectMany(c => settings[c].Devices.Where(d => parts.Contains(d.Id)).Select(d => names[c.Flow()][d.Id]))
                .FirstOrDefault();
            if (extra.BatteryPercent is { } percent && name is not null)
            {
                return new BatteryView(name, percent);
            }
        }

        return null;
    }

    public static BalanceView? Balance(IReadOnlyCollection<DeviceExtraState> extras)
    {
        if (!extras.Any(e => e.Dial is not null))
        {
            return null;
        }

        var active = DeviceAvailability.ActiveDial(extras);
        var dial = active ?? BalanceDial.Centered;
        return new BalanceView(active is not null, 0.5 + ((dial.Chat - dial.Game) / 2));
    }
}
