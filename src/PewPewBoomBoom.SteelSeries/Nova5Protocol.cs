using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.SteelSeries;

/// <param name="BatteryPercent">Null when the headset gives no usable reading.</param>
public sealed record HeadsetStatus(bool IsPoweredOn, int? BatteryPercent, BalanceDial Dial);

/// <summary>
/// The status exchange and announcements of the Arctis Nova 5 family. They are known from open source headset drivers
/// and were confirmed by recording a Nova 5X. Byte 0 of every report is the HID report id, which is always 0.
/// </summary>
public static class Nova5Protocol
{
    public const int ReportLength = 65;

    public static IHeadsetProtocol Instance { get; } = new Protocol();

    private const byte StatusCommand = 0xB0;
    private const byte DialAnnouncement = 0x45;
    private const byte BatteryAnnouncement = 0xB7;
    private const byte PowerAnnouncement = 0xB9;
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

        return new HeadsetStatus(report[2] == On, Battery(report[4]), Dial(report[6], report[7]));
    }

    /// <summary>Applies a change the headset announced by itself.</summary>
    /// <returns>Null for any other report.</returns>
    public static HeadsetStatus? Apply(HeadsetStatus status, ReadOnlySpan<byte> report)
    {
        if (report.Length < 4 || report[0] != 0)
        {
            return null;
        }

        return report[1] switch
        {
            DialAnnouncement when report[2] <= 100 && report[3] <= 100 => status with { Dial = Dial(report[2], report[3]) },
            BatteryAnnouncement => status with { BatteryPercent = Battery(report[2]) },
            PowerAnnouncement when report[2] is On or Off => status with { IsPoweredOn = report[2] == On },
            _ => null,
        };
    }

    private static int? Battery(byte percent) => percent <= 100 ? percent : null;

    private static BalanceDial Dial(byte game, byte chat) => new(game / 100.0, chat / 100.0);

    private sealed class Protocol : IHeadsetProtocol
    {
        public byte[] StatusRequest() => Nova5Protocol.StatusRequest();

        public HeadsetStatus? Parse(ReadOnlySpan<byte> report) => Nova5Protocol.Parse(report);

        public HeadsetStatus? Apply(HeadsetStatus status, ReadOnlySpan<byte> report) => Nova5Protocol.Apply(status, report);
    }
}
