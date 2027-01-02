using System.Runtime.InteropServices;
using PewPewBoomBoom.Windows.Interop;

namespace PewPewBoomBoom.Windows;

/// <summary>
/// Reads the battery level Windows keeps for Bluetooth devices. Nothing is sent to the device. Windows can also announce
/// changes, but only to a callback inside a DLL, and .NET callbacks are outside any.
/// </summary>
public sealed unsafe class WindowsBatterySource : IBatterySource
{
    /// <summary>Not documented by Microsoft. Windows' own Bluetooth settings show the same value.</summary>
    private static readonly PropertyKey Battery = new("104EA319-6EE2-4701-BD47-8DDBF425BBE5", 2);

    public IReadOnlyList<BatteryReading> Read()
    {
        var wanted = stackalloc[] { new DeviceQuery.PropertyId { Key = PropertyKey.Container }, new DeviceQuery.PropertyId { Key = Battery } };
        var hasBattery = new DeviceQuery.Filter { Operator = DeviceQuery.Exists, Property = new DeviceQuery.Property { Id = new DeviceQuery.PropertyId { Key = Battery } } };
        Marshal.ThrowExceptionForHR(DeviceQuery.DevGetObjects(DeviceQuery.Devices, 0, 2, wanted, 1, &hasBattery, out var count, out var devices));
        try
        {
            if (devices is null || count <= 0)
            {
                return [];
            }

            var readings = new List<BatteryReading>();
            foreach (ref readonly var device in new ReadOnlySpan<DeviceQuery.Device>(devices, count))
            {
                if (ReadingOf(device) is { } reading)
                {
                    readings.Add(reading);
                }
            }

            return readings;
        }
        finally
        {
            if (devices is not null)
            {
                DeviceQuery.DevFreeObjects(count, devices);
            }
        }
    }

    private static BatteryReading? ReadingOf(in DeviceQuery.Device device)
    {
        if (device.Properties is null || device.PropertyCount <= 0)
        {
            return null;
        }

        Guid? container = null;
        int? percent = null;
        foreach (ref readonly var property in new ReadOnlySpan<DeviceQuery.Property>(device.Properties, device.PropertyCount))
        {
            if (property.Value is null)
            {
                continue;
            }

            if (property.Type == DeviceQuery.GuidType && property.Size == sizeof(Guid) && property.Id.Key.Equals(PropertyKey.Container))
            {
                container = *(Guid*)property.Value;
            }
            else if (property.Type == DeviceQuery.ByteType && property.Size == sizeof(byte) && property.Id.Key.Equals(Battery))
            {
                percent = *(byte*)property.Value;
            }
        }

        return container is { } id && percent is { } level ? new BatteryReading(id, level) : null;
    }
}
