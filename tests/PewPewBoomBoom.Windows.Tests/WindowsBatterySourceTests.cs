using System.Runtime.CompilerServices;
using PewPewBoomBoom.Windows;
using PewPewBoomBoom.Windows.Interop;
using Xunit.Abstractions;

namespace PewPewBoomBoom.Tests;

/// <summary>Asks the real Windows. Without Bluetooth devices the list is empty.</summary>
[Trait("Category", "Integration")]
public class WindowsBatterySourceTests(ITestOutputHelper output)
{
    [Fact]
    public void Lists_what_Windows_knows() => Assert.All(new WindowsBatterySource().Read(), reading =>
    {
        output.WriteLine($"{reading}");
        Assert.NotEqual(Guid.Empty, reading.ContainerId);
        Assert.InRange(reading.Percent, 0, 100);
    });

    /// <summary>The sizes in the 64-bit Windows headers.</summary>
    [Fact]
    public void Structures_match_Windows()
    {
        Assert.Equal(32, Unsafe.SizeOf<DeviceQuery.PropertyId>());
        Assert.Equal(48, Unsafe.SizeOf<DeviceQuery.Property>());
        Assert.Equal(56, Unsafe.SizeOf<DeviceQuery.Filter>());
        Assert.Equal(32, Unsafe.SizeOf<DeviceQuery.Device>());
    }
}
