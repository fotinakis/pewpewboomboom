namespace PewPewBoomBoom.Core.Eq;

/// <summary>A process with sound and the channel whose curve it gets.</summary>
public sealed record EqApp(int ProcessId, string DeviceId, ChannelId Channel);

/// <summary>What every channel sounds like, and who plays on which channel.</summary>
/// <param name="Gains">In dB for each band. A channel that isn't changed is flat.</param>
public sealed record EqPlan(IReadOnlyDictionary<ChannelId, IReadOnlyList<double>> Gains, IReadOnlyList<EqApp> Apps);

/// <summary>Works out the curve that each app gets.</summary>
public static class EqPlanner
{
    /// <summary>The channels with an equalizer.</summary>
    public static bool HasEq(this ChannelId id) => id.Flow() == DeviceFlow.Render;

    /// <param name="sorted">The settings with a channel for each app.</param>
    public static EqPlan Plan(MixerSettings sorted, IEnumerable<AudioSession> managed) => new(
        Channels.All.Where(HasEq).ToDictionary(id => id, id => Gains(sorted, id)),
        [.. managed.Select(s => new EqApp(s.ProcessId, s.DeviceId, sorted.ChannelFor(s.IsSystemSounds ? null : s.AppKey))).Distinct()]);

    /// <summary>The outputs that need the equalizer: every one that the user can see in a channel that has one.</summary>
    public static IReadOnlyList<string> OutputsToInstall(MixerSettings settings, IEnumerable<AudioDevice> devices, Func<string, EqSupport> support)
    {
        var shown = Channels.All.Where(HasEq).SelectMany(id => settings[id].Devices).Where(d => !d.Hidden).Select(d => d.Id).ToHashSet();
        return [.. devices.Where(d => d.IsActive && shown.Contains(d.Id) && support(d.Id) == EqSupport.NotInstalled).Select(d => d.Id)];
    }

    /// <summary>Master's curve comes on top of a channel's own, as its volume does.</summary>
    private static IReadOnlyList<double> Gains(MixerSettings settings, ChannelId id)
    {
        var master = Curve(settings, ChannelId.Master);
        return id == ChannelId.Master ? master.Gains : [.. master.Gains.Zip(Curve(settings, id).Gains, (a, b) => a + b)];
    }

    private static EqCurve Curve(MixerSettings settings, ChannelId id) => settings[id].Eq is { IsOn: true } eq ? eq.Curve : EqCurve.Flat;
}
