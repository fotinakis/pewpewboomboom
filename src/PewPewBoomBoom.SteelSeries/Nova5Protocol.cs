using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.SteelSeries;

/// <param name="BatteryPercent">Null when the headset gives no usable reading.</param>
public sealed record HeadsetStatus(bool IsPoweredOn, int? BatteryPercent, BalanceDial Dial);

/// <summary>
/// The status exchange of the Arctis Nova 5 family. The status command is known from open source headset drivers. The
/// reply was confirmed by recording a Nova 5X. Byte 0 of every report is the HID report id, which is always 0.
/// </summary>
public static class Nova5Protocol
{
    public const int ReportLength = 65;
    private const byte StatusCommand = 0xB0;
    private const byte Off = 2;
    private const byte On = 3;

    /// <summary>Asks for the status. It changes nothing on the headset.</summary>
    public static byte[] StatusRequest()
    {
        var report = new byte[ReportLength];
        report[1] = StatusCommand;
        return report;
    }

    /// <returns>Null for any other report.</returns>
    public static HeadsetStatus? Parse(ReadOnlySpan<byte> report)
    {
        if (report.Length < 8 || report[0] != 0 || report[1] != StatusCommand || report[2] is not (On or Off) || report[6] > 100 || report[7] > 100)
        {
            return null;
        }

        return new HeadsetStatus(report[2] == On, report[4] <= 100 ? report[4] : null, new BalanceDial(report[6] / 100.0, report[7] / 100.0));
    }
}
