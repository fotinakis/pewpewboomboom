using System.IO;
using PewPewBoomBoom.App;

namespace PewPewBoomBoom.App.Tests;

public sealed class EqElevationTests : IDisposable
{
    private readonly string _tempDll = Path.Combine(Path.GetTempPath(), $"ppbb-eq-{Guid.NewGuid():N}.dll");

    [Fact]
    public void Normal_arguments_are_ignored_by_eq_elevation()
    {
        Assert.Null(EqElevation.TryRunCommand([]));
        Assert.Null(EqElevation.TryRunCommand(["--background"]));
        Assert.Null(EqElevation.TryRunCommand(["--settings", "custom.json"]));
    }

    [Fact]
    public void Extracts_valid_pe_dll_from_embedded_resource_or_dev_output()
    {
        Assert.True(EqElevation.TryExtractEmbeddedDll(_tempDll));
        var bytes = File.ReadAllBytes(_tempDll);
        Assert.True(bytes.Length > 10_000);
        Assert.Equal((byte)'M', bytes[0]);
        Assert.Equal((byte)'Z', bytes[1]);
    }

    public void Dispose()
    {
        if (File.Exists(_tempDll))
        {
            File.Delete(_tempDll);
        }
    }
}
