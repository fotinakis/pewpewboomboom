namespace PewPewBoomBoom.Core;

/// <summary>Turns settings and the state of Windows into what the screen shows.</summary>
public static class MixerViewBuilder
{
    public static MixerView Build(
        MixerSettings settings,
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
                [.. apps[id].OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(a => a.Key, StringComparer.Ordinal)]))],
            Balance(extras),
            settings.ShowAux,
            routingAvailable);
    }

    private static IEnumerable<AppView> Apps(MixerSettings settings, ILookup<string, AudioSession> running, IReadOnlySet<string> stuck) =>
        running.Select(app => new AppView(app.Key, app.First().AppName, true, stuck.Contains(app.Key)))
            .Concat(settings.Pins.Where(p => !running.Contains(p.Key)).Select(p => new AppView(p.Key, p.Value.Name, false, false)));

    private static BalanceView? Balance(IReadOnlyCollection<DeviceExtraState> extras)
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
