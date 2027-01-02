using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PewPewBoomBoom.Core;

public interface ISettingsStore
{
    MixerSettings Load();

    void Save(MixerSettings settings);
}

/// <summary>Keeps settings in one JSON file, migrating older schemas while preserving full compatibility.</summary>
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
            return (JsonFile.Read<SettingsDocument>(path) ?? new SettingsDocument()).ToDomain();
        }
        catch (JsonException)
        {
            File.Move(path, path + ".bad", overwrite: true);
            return new MixerSettings();
        }
    }

    public void Save(MixerSettings settings) => JsonFile.Write(path, SettingsDocument.FromDomain(settings));

    private sealed record SettingsDocument
    {
        public int Version { get; init; } = 1;

        public bool ShowAux { get; init; } = true;

        public bool LevelsInitialized { get; init; }

        public Dictionary<ChannelId, ChannelDocument?>? Channels { get; init; }

        public Dictionary<string, PinnedAppDocument?>? Pins { get; init; }

        public MixerSettings ToDomain() => new()
        {
            Version = Version,
            ShowAux = ShowAux,
            LevelsInitialized = LevelsInitialized,
            Channels = Core.Channels.All.ToImmutableDictionary(
                id => id,
                id => Channels?.GetValueOrDefault(id)?.ToDomain() ?? new ChannelSettings()),
            Pins = (Pins ?? [])
                .Where(p => p.Value is not null && Core.Channels.All.Contains(p.Value.Channel) && p.Value.Channel.AcceptsPins())
                .ToImmutableDictionary(p => p.Key, p => new PinnedApp(p.Value!.Name ?? p.Key, p.Value.Channel)),
        };

        public static SettingsDocument FromDomain(MixerSettings settings) => new()
        {
            Version = settings.Version,
            ShowAux = settings.ShowAux,
            LevelsInitialized = settings.LevelsInitialized,
            Channels = Core.Channels.All.ToDictionary(id => id, id => (ChannelDocument?)ChannelDocument.FromDomain(settings[id])),
            Pins = settings.Pins.ToDictionary(p => p.Key, p => (PinnedAppDocument?)new PinnedAppDocument { Name = p.Value.Name, Channel = p.Value.Channel }),
        };
    }

    private sealed record ChannelDocument
    {
        public double Volume { get; init; } = 1;

        public bool Muted { get; init; }

        public List<DeviceDocument?>? Devices { get; init; }

        public ChannelSettings ToDomain() => new()
        {
            Volume = Math.Clamp(Volume, 0, 1),
            Muted = Muted,
            Devices = [.. (Devices ?? []).Where(d => d?.Id is not null).DistinctBy(d => d!.Id!).Select(d => d!.ToDomain())],
        };

        public static ChannelDocument FromDomain(ChannelSettings channel) => new()
        {
            Volume = channel.Volume,
            Muted = channel.Muted,
            Devices = [.. channel.Devices.Select(DeviceDocument.FromDomain)],
        };
    }

    private sealed record DeviceDocument
    {
        public string? Id { get; init; }

        public string? Name { get; init; }

        public string? FullName { get; init; }

        public bool Enabled { get; init; } = true;

        /// <summary>Present only in settings files from 0.4.0 and before, where it also kept a channel from using a device.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool Hidden { get; init; }

        public DeviceEntry ToDomain()
        {
            var id = Id!;
            var name = Name ?? FullName ?? id;
            return new DeviceEntry(id, name, FullName ?? name, Enabled && !Hidden);
        }

        public static DeviceDocument FromDomain(DeviceEntry device) => new()
        {
            Id = device.Id,
            Name = device.Name,
            FullName = device.FullName,
            Enabled = device.Enabled,
        };
    }

    private sealed record PinnedAppDocument
    {
        public string? Name { get; init; }

        public ChannelId Channel { get; init; }
    }
}
