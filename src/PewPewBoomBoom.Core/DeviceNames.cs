using System.Text.RegularExpressions;

namespace PewPewBoomBoom.Core;

/// <summary>
/// Short device names. Windows calls devices "Part (Product)", such as "Headphones (Wireless Headset)" or
/// "Gaming Monitor (HDMI Audio)", so the useful half depends on the part.
/// </summary>
public static partial class DeviceNames
{
    private static readonly HashSet<string> PlainParts = new(StringComparer.OrdinalIgnoreCase)
    {
        "Speakers", "Speaker", "Headphones", "Headphone", "Headset", "Headset Earphone", "Earphone", "Microphone", "Headset Microphone", "Microphone Array", "Line", "Line In", "Line Out", "Digital Output",
    };

    /// <returns>Names by device id. They don't depend on a channel's order.</returns>
    public static IReadOnlyDictionary<string, string> Unique(IEnumerable<DeviceEntry> devices)
    {
        var all = devices.DistinctBy(d => d.Id).ToList();
        var products = all.Select(Product).ToLookup(p => p);
        var result = new Dictionary<string, string>();
        foreach (var group in all.GroupBy(d => Product(d) is { } product && products[product].Count() == 1 ? product : d.Name))
        {
            var number = 0;
            foreach (var device in group.OrderBy(d => d.Id, StringComparer.Ordinal))
            {
                number++;
                result[device.Id] = number == 1 ? group.Key : $"{group.Key} {number}";
            }
        }

        return result;
    }

    /// <summary>Windows adds "2- " to a product's name when it moves to another USB port.</summary>
    public static string WithoutPortNumber(string name) => PortNumber().Replace(name, "$1");

    /// <returns>The product, when the part alone says too little.</returns>
    private static string? Product(DeviceEntry device) =>
        PlainParts.Contains(device.Name) && device.FullName.StartsWith($"{device.Name} (", StringComparison.Ordinal) && device.FullName.EndsWith(')')
            ? WithoutPortNumber(device.FullName[(device.Name.Length + 2)..^1])
            : null;

    [GeneratedRegex(@"(^|\()\d+- ")]
    private static partial Regex PortNumber();
}
