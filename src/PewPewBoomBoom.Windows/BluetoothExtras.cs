using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Windows;

/// <summary>Reports the battery of every Bluetooth device that tells Windows its level, whatever the brand.</summary>
public sealed class BluetoothExtras(IBatterySource source, TimeSpan? readInterval = null) : BackgroundExtras(readInterval ?? TimeSpan.FromSeconds(10))
{
    protected override Task LookAsync(CancellationToken cancel)
    {
        // One headset can report through several Bluetooth services. The lowest level is the safe one to show.
        Publish(
        [
            .. source.Read()
                .Where(r => r.Percent is >= 0 and <= 100)
                .GroupBy(r => r.ContainerId)
                .OrderBy(g => g.Key)
                .Select(g => new DeviceExtraState(g.Key, null, null, g.Min(r => r.Percent))),
        ]);
        return Task.CompletedTask;
    }
}
