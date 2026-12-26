using PewPewBoomBoom.Core.Eq;

namespace PewPewBoomBoom.Core;

/// <summary>An immutable picture of the mixer for the screen.</summary>
public sealed record MixerView(
    IReadOnlyList<ChannelView> Channels,
    BalanceView? Balance,
    IReadOnlyList<BatteryView> Batteries,
    bool ShowAux,
    bool RoutingAvailable);

public sealed record ChannelView(
    ChannelId Id,
    double Volume,
    bool IsMuted,
    IReadOnlyList<DeviceView> Devices,
    IReadOnlyList<AppView> Apps,
    EqView? Eq = null);

/// <summary>Absent for a channel without an equalizer.</summary>
/// <param name="Support">Whether it works on the output the channel uses now.</param>
public sealed record EqView(EqSupport Support, bool IsOn, EqCurve Curve);

/// <param name="IsAvailable">Connected and switched on.</param>
/// <param name="IsInUse">The channel plays through this device now.</param>
public sealed record DeviceView(
    string Id,
    string Name,
    string FullName,
    bool IsEnabled,
    bool IsHidden,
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
