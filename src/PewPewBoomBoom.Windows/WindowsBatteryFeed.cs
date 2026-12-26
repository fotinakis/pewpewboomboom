using System.ComponentModel;
using System.Runtime.InteropServices;
using PewPewBoomBoom.Windows.Interop;

namespace PewPewBoomBoom.Windows;

/// <summary>
/// Follows the battery level Windows keeps for Bluetooth devices. Windows calls back when a level changes, so nothing is
/// asked again and again and nothing is sent to the device.
/// </summary>
public sealed unsafe class WindowsBatteryFeed : IBatteryFeed
{
    /// <summary>Not documented by Microsoft. Windows' own Bluetooth settings show the same value.</summary>
    private static readonly PropertyKey Battery = new("104EA319-6EE2-4701-BD47-8DDBF425BBE5", 2);
    private static readonly PropertyKey Container = new("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C", 2);

    /// <summary>Held here because Windows keeps only a pointer to it.</summary>
    private readonly DeviceQuery.ResultCallback _callback;
    private nint _query;

    public WindowsBatteryFeed() => _callback = OnResult;

    public event Action<string, BatteryReading>? Read;

    public event Action<string>? Removed;

    public event Action? Listed;

    public void Start()
    {
        var wanted = stackalloc[] { new DeviceQuery.PropertyId { Key = Container }, new DeviceQuery.PropertyId { Key = Battery } };
        var hasBattery = new DeviceQuery.Filter { Operator = DeviceQuery.Exists, Property = new DeviceQuery.Property { Id = new DeviceQuery.PropertyId { Key = Battery } } };
        var result = DeviceQuery.DevCreateObjectQuery(DeviceQuery.Devices, DeviceQuery.KeepUpdating, 2, wanted, 1, &hasBattery, _callback, 0, out _query);
        if (result < 0)
        {
            throw new Win32Exception(result);
        }
    }

    public void Dispose()
    {
        if (_query != 0)
        {
            // Returns once no callback is running.
            DeviceQuery.DevCloseObjectQuery(_query);
            _query = 0;
        }
    }

    private void OnResult(nint query, nint context, DeviceQuery.Result* result)
    {
        switch (result->Action)
        {
            case DeviceQuery.StateChanged:
                // Listed, or given up. Either way there is nothing more to wait for.
                if (result->State != DeviceQuery.Initialized)
                {
                    Listed?.Invoke();
                }

                break;
            case DeviceQuery.Added or DeviceQuery.Updated:
                Read?.Invoke(new string(result->Device.Id), ReadingOf(result->Device));
                break;
            case DeviceQuery.Removed:
                Removed?.Invoke(new string(result->Device.Id));
                break;
        }
    }

    private static BatteryReading ReadingOf(in DeviceQuery.Device device)
    {
        Guid? container = null;
        int? percent = null;
        foreach (ref readonly var property in new ReadOnlySpan<DeviceQuery.Property>(device.Properties, device.PropertyCount))
        {
            if (property.Type == DeviceQuery.GuidType && property.Size == sizeof(Guid) && property.Id.Key.Equals(Container))
            {
                container = *(Guid*)property.Value;
            }
            else if (property.Type == DeviceQuery.ByteType && property.Size == sizeof(byte) && property.Id.Key.Equals(Battery))
            {
                percent = *(byte*)property.Value;
            }
        }

        return new BatteryReading(container, percent);
    }
}
