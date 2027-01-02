namespace PewPewBoomBoom.SteelSeries;

/// <summary>Protocol operations for a supported headset family.</summary>
public interface IHeadsetProtocol
{
    byte[] StatusRequest();

    HeadsetStatus? Parse(ReadOnlySpan<byte> report);

    HeadsetStatus? Apply(HeadsetStatus status, ReadOnlySpan<byte> report);
}

public sealed record HidEndpoint(string InterfaceName, ushort UsagePage, uint Access);

/// <summary>Describes how to locate and communicate with a supported USB HID headset dongle.</summary>
public sealed record HeadsetModel(
    string Name,
    int VendorId,
    int ProductId,
    HidEndpoint Status,
    HidEndpoint Announcements,
    int ReportLength,
    IHeadsetProtocol Protocol)
{
    public bool MatchesPath(string path, HidEndpoint endpoint) =>
        path.Contains(endpoint.InterfaceName, StringComparison.OrdinalIgnoreCase)
        && path.Contains($"vid_{VendorId:x4}", StringComparison.OrdinalIgnoreCase)
        && path.Contains($"pid_{ProductId:x4}", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Supported dongle models. Add a model only after confirming its interface layout and protocol.</summary>
public static class HeadsetModels
{
    private const int SteelSeriesVendorId = 0x1038;
    private static readonly HidEndpoint NovaStatus = new("mi_03", 0xFFC0, 0xC0000000);
    private static readonly HidEndpoint NovaAnnouncements = new("mi_05", 0xFF00, 0x80000000);

    public static IReadOnlyList<HeadsetModel> All { get; } =
    [
        new("Arctis Nova 5X", SteelSeriesVendorId, 0x2264, NovaStatus, NovaAnnouncements, Nova5Protocol.ReportLength, Nova5Protocol.Instance),
    ];
}
