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
        bool routingAvailable,
        EqSystemStatus eqStatus = EqSystemStatus.Disabled,
        IReadOnlyDictionary<ChannelId, ResolvedChannelEq>? resolvedEq = null)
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
                    d.Id, names[id.Flow()][d.Id], d.FullName, d.Enabled, availableIds.Contains(d.Id), d.Id == targets[id]))],
                ChannelViewEditor.InOrder(apps[id]),
                BuildEq(id, settings, runningApps, resolvedEq)))],
            Balance(extras),
            Batteries(settings, devices, names, extras),
            settings.ShowAux,
            routingAvailable,
            eqStatus);
    }

    private static ChannelEqView? BuildEq(
        ChannelId id,
        MixerSettings settings,
        ILookup<string, AudioSession> runningApps,
        IReadOnlyDictionary<ChannelId, ResolvedChannelEq>? preResolved)
    {
        if (!id.SupportsEq())
        {
            return null;
        }

        var eq = settings[id].Eq;
        var resolved = preResolved is not null && preResolved.TryGetValue(id, out var existing)
            ? existing
            : EqResolver.Resolve(id, eq, runningApps.Where(g => settings.ChannelFor(g.Key) == id).SelectMany(g => g));
        return new ChannelEqView(
            eq.Enabled,
            resolved.IsActive,
            resolved.PresetId,
            resolved.PresetName,
            eq.AutoSwitchGames,
            resolved.AutoMatchedGameKey,
            resolved.AutoMatchedGameName,
            eq.Tilt,
            resolved.BaseBands,
            resolved.EffectiveBands,
            resolved.PreampDb);
    }

    /// <summary>Running apps, and pinned ones that aren't running. Master lists only what is running.</summary>
    private static IEnumerable<AppView> Apps(MixerSettings settings, ILookup<string, AudioSession> running, IReadOnlySet<string> stuck) =>
        running.Select(app => new AppView(app.Key, app.First().AppName, true, stuck.Contains(app.Key)))
            .Concat(settings.Pins.Where(p => p.Value.Channel != ChannelId.Master && !running.Contains(p.Key)).Select(p => new AppView(p.Key, p.Value.Name, false, false)));

    /// <summary>One for each product, in the order of the channels' devices.</summary>
    private static List<BatteryView> Batteries(
        MixerSettings settings,
        IReadOnlyCollection<AudioDevice> devices,
        Dictionary<DeviceFlow, IReadOnlyDictionary<string, string>> names,
        IReadOnlyCollection<DeviceExtraState> extras)
    {
        var containers = devices.Where(d => d.IsActive && d.ContainerId is not null).ToDictionary(d => d.Id, d => d.ContainerId);
        return
        [
            .. from part in Channels.All.SelectMany(c => settings[c].Devices.Select(d => (d.Id, Name: names[c.Flow()][d.Id])))
                   .Where(d => containers.ContainsKey(d.Id))
                   .DistinctBy(d => containers[d.Id])
               join extra in extras.Where(e => e.IsPoweredOn != false) on containers[part.Id] equals extra.ContainerId
               let percent = extra.BatteryPercent
               where percent is not null
               select new BatteryView(part.Name, percent ?? 0),
        ];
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
