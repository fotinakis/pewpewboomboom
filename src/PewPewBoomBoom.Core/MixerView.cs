using System.Collections.Immutable;

namespace PewPewBoomBoom.Core;

/// <summary>An immutable picture of the mixer for the screen.</summary>
public sealed record MixerView(
    IReadOnlyList<ChannelView> Channels,
    BalanceView? Balance,
    IReadOnlyList<BatteryView> Batteries,
    bool ShowAux,
    bool RoutingAvailable,
    EqSystemStatus EqStatus = EqSystemStatus.Disabled);

public sealed record ChannelView(
    ChannelId Id,
    double Volume,
    bool IsMuted,
    IReadOnlyList<DeviceView> Devices,
    IReadOnlyList<AppView> Apps,
    ChannelEqView? Eq = null);

public sealed record ChannelEqView(
    bool IsEnabled,
    bool IsActive,
    string PresetId,
    string PresetName,
    bool AutoSwitchGames,
    string? AutoMatchedGameKey,
    string? AutoMatchedGameName,
    EqTilt Tilt,
    ImmutableArray<EqBand> BaseBands,
    ImmutableArray<EqBand> EffectiveBands,
    double PreampDb);

/// <param name="IsEnabled">The channel may use it. Otherwise it is only on offer.</param>
/// <param name="IsAvailable">Connected and switched on.</param>
/// <param name="IsInUse">The channel plays through this device now.</param>
public sealed record DeviceView(
    string Id,
    string Name,
    string FullName,
    bool IsEnabled,
    bool IsAvailable,
    bool IsInUse);

public sealed record AppView(string Key, string Name, bool IsRunning, bool NeedsRestart);

/// <summary>Present only when a connected device has a balance dial.</summary>
/// <param name="Position">0 is all game, 1 is all chat.</param>
public sealed record BalanceView(bool IsActive, double Position);

/// <summary>The battery of a connected device. Absent while the device is switched off.</summary>
/// <param name="Name">The device's name, as in the channels.</param>
/// <param name="Percent">0 to 100.</param>
public sealed record BatteryView(string Name, int Percent)
{
    public bool IsLow => Percent <= 15;
}
