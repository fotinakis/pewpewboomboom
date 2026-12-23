using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Tests;

/// <summary>Short ways to make test data.</summary>
internal static class Build
{
    public static MixerSettings Settings(params (ChannelId Channel, string[] Devices)[] channels) =>
        channels.Aggregate(new MixerSettings { LevelsInitialized = true }, (s, c) =>
            s.With(c.Channel, x => x with { Devices = [.. c.Devices.Select(d => new DeviceEntry(d, d, d))] }));

    public static AudioDevice Device(string id, DeviceFlow flow = DeviceFlow.Render) => new(id, id, id, flow, true);

    public static AudioSession Session(int pid, string? key, string device, bool playing = true, float volume = 1, bool muted = false) =>
        new($"{key}/{pid}/{device}", device, pid, key, key ?? "", false, playing, volume, muted);

    public static AudioSnapshot Snapshot(IReadOnlyList<AudioDevice> devices, IReadOnlyList<AudioSession>? sessions = null, string? render = null, string? capture = null, Dictionary<int, string?>? routes = null) =>
        new(devices, sessions ?? [], [render, render, render], [capture, capture, capture], routes ?? []);

    public static Dictionary<ChannelId, string?> Targets(string? master = null, string? game = null, string? chat = null, string? mic = null, string? aux = null) => new()
    {
        [ChannelId.Master] = master,
        [ChannelId.Game] = game,
        [ChannelId.Chat] = chat,
        [ChannelId.Mic] = mic,
        [ChannelId.Aux] = aux,
    };

    public static string[] Ids(this MixerSettings settings, ChannelId channel) => [.. settings[channel].Devices.Select(d => d.Id)];
}
