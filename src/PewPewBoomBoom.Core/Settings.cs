using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace PewPewBoomBoom.Core;

public enum ChannelId
{
    Master,
    Game,
    Chat,
    Mic,
    Aux,
}

public static class Channels
{
    public static ImmutableArray<ChannelId> All { get; } = [.. Enum.GetValues<ChannelId>()];

    public static DeviceFlow Flow(this ChannelId id) => id == ChannelId.Mic ? DeviceFlow.Capture : DeviceFlow.Render;

    /// <summary>Apps can be pinned here. A pin to Master keeps an app there that would otherwise be sorted elsewhere.</summary>
    public static bool AcceptsPins(this ChannelId id) => id.Flow() == DeviceFlow.Render;
}

/// <summary>A device's place in one channel's order.</summary>
/// <param name="Enabled">The channel may use it. Otherwise it is only on offer.</param>
public sealed record DeviceEntry(string Id, string Name, string FullName, bool Enabled = true)
{
    /// <summary>Set only in settings files from 0.4.0 and before, where it also kept a channel from using a device.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Hidden { get; init; }
}

public sealed record ChannelSettings
{
    public double Volume { get; init; } = 1;

    public bool Muted { get; init; }

    /// <summary>Most preferred first.</summary>
    public ImmutableList<DeviceEntry> Devices { get; init; } = [];
}

public sealed record PinnedApp(string Name, ChannelId Channel);

/// <summary>Everything the user has chosen. This is the truth that Windows is made to match.</summary>
public sealed record MixerSettings
{
    public int Version { get; init; } = 1;

    public bool ShowAux { get; init; } = true;

    /// <summary>False until starting levels have been taken from Windows.</summary>
    public bool LevelsInitialized { get; init; }

    public ImmutableDictionary<ChannelId, ChannelSettings> Channels { get; init; } =
        Core.Channels.All.ToImmutableDictionary(id => id, _ => new ChannelSettings());

    /// <summary>Keyed by <see cref="AudioSession.AppKey"/>.</summary>
    public ImmutableDictionary<string, PinnedApp> Pins { get; init; } = ImmutableDictionary<string, PinnedApp>.Empty;

    public ChannelSettings this[ChannelId id] => Channels[id];

    public MixerSettings With(ChannelId id, Func<ChannelSettings, ChannelSettings> change)
    {
        var current = Channels[id];
        var next = change(current);
        return ReferenceEquals(current, next) ? this : this with { Channels = Channels.SetItem(id, next) };
    }

    /// <summary>The channel an app plays through. Pins to a channel that isn't shown wait on Master.</summary>
    public ChannelId ChannelFor(string? appKey) =>
        appKey is not null && Pins.TryGetValue(appKey, out var pin) && (pin.Channel != ChannelId.Aux || ShowAux)
            ? pin.Channel
            : ChannelId.Master;
}
