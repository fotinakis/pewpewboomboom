using System.Collections.Immutable;

namespace PewPewBoomBoom.Core;

/// <summary>What the user can change. Each method returns new settings, or the same ones when nothing changed.</summary>
public static class SettingsEditor
{
    public static MixerSettings SetVolume(MixerSettings settings, ChannelId channel, double volume) =>
        settings.With(channel, c => c with { Volume = Math.Clamp(volume, 0, 1) });

    public static MixerSettings SetMuted(MixerSettings settings, ChannelId channel, bool muted) =>
        settings.With(channel, c => c with { Muted = muted });

    /// <summary>A device that is enabled or disabled goes last.</summary>
    public static MixerSettings SetDeviceEnabled(MixerSettings settings, ChannelId channel, string deviceId, bool enabled) =>
        settings[channel].Devices.Find(d => d.Id == deviceId) is { } entry && entry.Enabled != enabled
            ? settings.With(channel, c => c with { Devices = c.Devices.Remove(entry).Add(entry with { Enabled = enabled }) })
            : settings;

    /// <summary>Moves a device in front of another, or to the end when <paramref name="beforeId"/> is null.</summary>
    public static MixerSettings MoveDevice(MixerSettings settings, ChannelId channel, string deviceId, string? beforeId) =>
        settings.With(channel, c => ListOrder.Move(c.Devices, d => d.Id, deviceId, beforeId) is var moved && moved == c.Devices ? c : c with { Devices = [.. moved] });

    /// <summary>Sends an app to a channel and keeps it there.</summary>
    public static MixerSettings PinApp(MixerSettings settings, string appKey, string appName, ChannelId channel) =>
        channel.AcceptsPins() ? settings with { Pins = settings.Pins.SetItem(appKey, new PinnedApp(appName, channel)) } : settings;

    public static MixerSettings SetShowAux(MixerSettings settings, bool show) => settings with { ShowAux = show };

    public static MixerSettings SetEqEnabled(MixerSettings settings, ChannelId channel, bool enabled) =>
        channel.SupportsEq()
            ? settings.With(channel, c => c.Eq.Enabled == enabled ? c : c with { Eq = c.Eq with { Enabled = enabled } })
            : settings;

    /// <summary>
    /// Selects a static EQ preset for a render channel. When <paramref name="forGameAppKey"/> is supplied on
    /// <see cref="ChannelId.Game"/>, it records a per-game override instead of changing the default preset.
    /// </summary>
    public static MixerSettings SetEqPreset(MixerSettings settings, ChannelId channel, string presetId, string? forGameAppKey = null)
    {
        if (!channel.SupportsEq())
        {
            return settings;
        }

        var isOff = string.Equals(presetId, EqPresets.OffId, StringComparison.OrdinalIgnoreCase);
        return settings.With(channel, c =>
        {
            var nextEnabled = isOff ? c.Eq.Enabled : true;
            if (channel == ChannelId.Game && !string.IsNullOrWhiteSpace(forGameAppKey))
            {
                var nextOverrides = c.Eq.GamePresets.SetItem(forGameAppKey, presetId);
                return c with { Eq = c.Eq with { Enabled = nextEnabled, GamePresets = nextOverrides } };
            }

            return c with { Eq = c.Eq with { Enabled = nextEnabled, PresetId = presetId } };
        });
    }

    public static MixerSettings SetEqTilt(MixerSettings settings, ChannelId channel, EqTilt tilt)
    {
        if (!channel.SupportsEq())
        {
            return settings;
        }

        var clamped = tilt.Clamp();
        return settings.With(channel, c =>
        {
            var nextEnabled = !clamped.IsNeutral || c.Eq.Enabled;
            return c.Eq.Tilt == clamped && c.Eq.Enabled == nextEnabled
                ? c
                : c with { Eq = c.Eq with { Enabled = nextEnabled, Tilt = clamped } };
        });
    }

    public static MixerSettings SetEqBands(MixerSettings settings, ChannelId channel, ImmutableArray<EqBand> bands)
    {
        if (!channel.SupportsEq())
        {
            return settings;
        }

        var clamped = bands.IsDefaultOrEmpty
            ? []
            : bands.Select(b => b.Clamp()).ToImmutableArray();
        return settings.With(channel, c => c with
        {
            Eq = c.Eq with
            {
                Enabled = true,
                PresetId = EqPresets.CustomId,
                CustomBands = clamped,
            },
        });
    }

    public static MixerSettings SetEqAutoSwitchGames(MixerSettings settings, bool enabled) =>
        settings.With(ChannelId.Game, c =>
            c.Eq.AutoSwitchGames == enabled ? c : c with { Eq = c.Eq with { AutoSwitchGames = enabled } });

    public static MixerSettings ResetChannelEq(MixerSettings settings, ChannelId channel) =>
        channel.SupportsEq()
            ? settings.With(channel, c =>
            {
                var nextPreset = string.Equals(c.Eq.PresetId, EqPresets.CustomId, StringComparison.OrdinalIgnoreCase)
                    ? EqPresets.OffId
                    : c.Eq.PresetId;
                return c with
                {
                    Eq = c.Eq with
                    {
                        PresetId = nextPreset,
                        Tilt = EqTilt.Neutral,
                        CustomBands = [],
                    },
                };
            })
            : settings;
}
