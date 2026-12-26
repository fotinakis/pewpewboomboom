using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using PewPewBoomBoom.Windows;
using PewPewBoomBoom.Windows.Interop;
using Xunit.Abstractions;

namespace PewPewBoomBoom.Tests;

/// <summary>Asks the real Windows. Without Bluetooth devices the list is empty.</summary>
public class WindowsBatteryFeedTests(ITestOutputHelper output)
{
    [Fact]
    public async Task Lists_what_Windows_knows()
    {
        var readings = new ConcurrentBag<BatteryReading>();
        var listed = new TaskCompletionSource();
        using var feed = new WindowsBatteryFeed();
        feed.Read += (_, reading) => readings.Add(reading);
        feed.Listed += () => listed.TrySetResult();
        feed.Start();
        await listed.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.All(readings, reading =>
        {
            output.WriteLine($"{reading}");
            Assert.NotNull(reading.ContainerId);
            Assert.InRange(reading.Percent ?? -1, 0, 100);
        });
    }

    /// <summary>The sizes in the 64-bit Windows headers.</summary>
    [Fact]
    public void Structures_match_Windows()
    {
        Assert.Equal(32, Unsafe.SizeOf<DeviceQuery.PropertyId>());
        Assert.Equal(48, Unsafe.SizeOf<DeviceQuery.Property>());
        Assert.Equal(56, Unsafe.SizeOf<DeviceQuery.Filter>());
        Assert.Equal(32, Unsafe.SizeOf<DeviceQuery.Device>());
        Assert.Equal(40, Unsafe.SizeOf<DeviceQuery.Result>());
    }
}
