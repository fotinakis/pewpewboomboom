namespace PewPewBoomBoom.Core;

/// <summary>Works out what a channel will look like after a change, so the screen can show it before the mixer has made it.</summary>
public static class ChannelViewEditor
{
    /// <summary>Moves a device in front of another, or to the end when <paramref name="beforeId"/> is null.</summary>
    public static ChannelView MoveDevice(ChannelView view, string deviceId, string? beforeId)
    {
        if (deviceId == beforeId || view.Devices.FirstOrDefault(d => d.Id == deviceId) is not { } device)
        {
            return view;
        }

        var devices = view.Devices.Where(d => d.Id != deviceId).ToList();
        var index = devices.FindIndex(d => d.Id == beforeId);
        devices.Insert(index < 0 ? devices.Count : index, device);
        return view with { Devices = devices };
    }

    /// <summary>A device that is enabled or disabled goes last.</summary>
    public static ChannelView SetDeviceEnabled(ChannelView view, string deviceId, bool enabled) =>
        view.Devices.FirstOrDefault(d => d.Id == deviceId) is { } device && device.IsEnabled != enabled
            ? view with { Devices = [.. view.Devices.Where(d => d != device), device with { IsEnabled = enabled }] }
            : view;

    /// <summary>Adds an app where the channel will list it.</summary>
    public static ChannelView AddApp(ChannelView view, AppView app) =>
        view.Apps.Any(a => a.Key == app.Key) ? view : view with { Apps = InOrder(view.Apps.Append(app)) };

    public static ChannelView RemoveApp(ChannelView view, string appKey) => view with { Apps = [.. view.Apps.Where(a => a.Key != appKey)] };

    public static IReadOnlyList<AppView> InOrder(IEnumerable<AppView> apps) =>
        [.. apps.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(a => a.Key, StringComparer.Ordinal)];
}
