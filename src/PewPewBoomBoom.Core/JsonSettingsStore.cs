using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PewPewBoomBoom.Core;

public interface ISettingsStore
{
    MixerSettings Load();

    void Save(MixerSettings settings);
}

/// <summary>Keeps settings in one JSON file. A crash while saving leaves the previous file intact.</summary>
public sealed class JsonSettingsStore(string path) : ISettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public MixerSettings Load()
    {
        if (!File.Exists(path))
        {
            return new MixerSettings();
        }

        try
        {
            return Repair(JsonSerializer.Deserialize<MixerSettings>(File.ReadAllText(path), Options) ?? new MixerSettings());
        }
        catch (JsonException)
        {
            File.Move(path, path + ".bad", overwrite: true);
            return new MixerSettings();
        }
    }

    public void Save(MixerSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings, Options));
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>A hand-edited file can have gaps and out-of-range levels.</summary>
    private static MixerSettings Repair(MixerSettings settings) => settings with
    {
        Channels = Channels.All.ToImmutableDictionary(id => id, id => Repair(settings.Channels?.GetValueOrDefault(id))),
        Pins = (settings.Pins ?? ImmutableDictionary<string, PinnedApp>.Empty)
            .Where(p => p.Value is not null && p.Value.Channel.AcceptsPins())
            .ToImmutableDictionary(),
    };

    private static ChannelSettings Repair(ChannelSettings? channel) => channel is null
        ? new ChannelSettings()
        : channel with
        {
            Volume = Math.Clamp(channel.Volume, 0, 1),
            Devices = [.. (channel.Devices ?? []).Where(d => d?.Id is not null).DistinctBy(d => d.Id)],
        };
}
