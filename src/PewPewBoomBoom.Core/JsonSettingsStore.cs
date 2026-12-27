using System.Collections.Immutable;
using System.Text.Json;

namespace PewPewBoomBoom.Core;

public interface ISettingsStore
{
    MixerSettings Load();

    void Save(MixerSettings settings);
}

/// <summary>Keeps settings in one JSON file.</summary>
public sealed class JsonSettingsStore(string path) : ISettingsStore
{
    public MixerSettings Load()
    {
        if (!File.Exists(path))
        {
            return new MixerSettings();
        }

        try
        {
            return Repair(JsonFile.Read<MixerSettings>(path) ?? new MixerSettings());
        }
        catch (JsonException)
        {
            File.Move(path, path + ".bad", overwrite: true);
            return new MixerSettings();
        }
    }

    public void Save(MixerSettings settings) => JsonFile.Write(path, settings);

    /// <summary>A hand-edited file can have gaps and out-of-range levels. An older one can have hidden devices.</summary>
    private static MixerSettings Repair(MixerSettings settings) => settings with
    {
        Channels = Channels.All.ToImmutableDictionary(id => id, id => Repair(settings.Channels?.GetValueOrDefault(id))),
        Pins = (settings.Pins ?? ImmutableDictionary<string, PinnedApp>.Empty)
            .Where(p => p.Value is not null && Channels.All.Contains(p.Value.Channel) && p.Value.Channel.AcceptsPins())
            .ToImmutableDictionary(p => p.Key, p => p.Value with { Name = p.Value.Name ?? p.Key }),
    };

    private static ChannelSettings Repair(ChannelSettings? channel) => channel is null
        ? new ChannelSettings()
        : channel with
        {
            Volume = Math.Clamp(channel.Volume, 0, 1),
            Devices = [.. (channel.Devices ?? []).Where(d => d?.Id is not null).DistinctBy(d => d.Id).Select(Repair)],
        };

    private static DeviceEntry Repair(DeviceEntry device)
    {
        var name = device.Name ?? device.FullName ?? device.Id;
        return device with { Name = name, FullName = device.FullName ?? name, Enabled = device.Enabled && !device.Hidden, Hidden = false };
    }
}
