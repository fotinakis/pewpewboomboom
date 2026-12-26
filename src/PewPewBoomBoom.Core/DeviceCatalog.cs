using System.Collections.Immutable;

namespace PewPewBoomBoom.Core;

/// <summary>Keeps each channel's saved device order in step with the devices Windows has.</summary>
public static class DeviceCatalog
{
    /// <returns>The same settings when nothing changed.</returns>
    public static MixerSettings Sync(MixerSettings settings, AudioSnapshot snapshot) =>
        Channels.All.Aggregate(settings, (s, id) => s.With(id, channel =>
        {
            var devices = Sync(channel.Devices, id.Flow(), snapshot);
            return devices.SequenceEqual(channel.Devices) ? channel : channel with { Devices = devices };
        }));

    private static ImmutableList<DeviceEntry> Sync(ImmutableList<DeviceEntry> entries, DeviceFlow flow, AudioSnapshot snapshot)
    {
        var active = snapshot.Devices.Where(d => d.Flow == flow && d.IsActive).ToDictionary(d => d.Id);
        var defaults = flow == DeviceFlow.Render ? snapshot.DefaultRenderIds : snapshot.DefaultCaptureIds;
        var hasPhysical = active.Values.Any(d => !d.IsVirtual);
        var added = active.Values.Where(d => !entries.Exists(e => e.Id == d.Id))
            .OrderBy(d => d.Kind)
            .ThenBy(d => defaults.Contains(d.Id) ? 0 : 1)

            // The default can be another mixer's virtual device. Its sound still comes out of a real one.
            .ThenByDescending(d => snapshot.Sessions.Any(s => s.DeviceId == d.Id && s.IsPlaying))
            .ThenByDescending(d => snapshot.Sessions.Count(s => s.DeviceId == d.Id))
            .ThenBy(d => d.FullName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(d => d.Id, StringComparer.Ordinal)
            .ToList();

        var result = entries.ConvertAll(e => active.TryGetValue(e.Id, out var d) ? e with { Name = d.Name, FullName = d.FullName } : e);
        foreach (var device in added)
        {
            // Windows gives a device a new id when it moves to another USB port. If exactly one missing
            // device has the same name, this is that device, so it keeps its place.
            var missing = result.FindAll(e => !active.ContainsKey(e.Id) && SameName(e.FullName, device.FullName));
            result = missing.Count == 1 && added.Count(d => SameName(d.FullName, device.FullName)) == 1
                ? result.Replace(missing[0], missing[0] with { Id = device.Id, Name = device.Name, FullName = device.FullName })

                // Virtual devices usually belong to another mixer, so they start out of the way.
                : result.Add(new DeviceEntry(device.Id, device.Name, device.FullName, Enabled: !device.IsVirtual || !hasPhysical));
        }

        return result;
    }

    private static bool SameName(string a, string b) => DeviceNames.WithoutPortNumber(a) == DeviceNames.WithoutPortNumber(b);
}
