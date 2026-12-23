namespace PewPewBoomBoom.Core;

/// <summary>Short device names, numbered where two devices share one.</summary>
public static class DeviceNames
{
    /// <returns>Names by device id. The number doesn't depend on a channel's order.</returns>
    public static IReadOnlyDictionary<string, string> Unique(IEnumerable<DeviceEntry> devices)
    {
        var result = new Dictionary<string, string>();
        foreach (var group in devices.DistinctBy(d => d.Id).GroupBy(d => d.Name))
        {
            var number = 0;
            foreach (var device in group.OrderBy(d => d.Id, StringComparer.Ordinal))
            {
                number++;
                result[device.Id] = number == 1 ? device.Name : $"{device.Name} {number}";
            }
        }

        return result;
    }
}
