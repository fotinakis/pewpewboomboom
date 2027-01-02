using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Tests;

public class ChannelProjectionTests
{
    private static ChannelView View(double volume, params string[] devices) =>
        new(ChannelId.Game, volume, false, [.. devices.Select(id => new DeviceView(id, id, id, true, true, false))], []);

    [Fact]
    public void Keeps_unapplied_expectations_over_stale_server_views()
    {
        var projection = new ChannelProjection();
        var initial = View(0.5, "a", "b");
        projection.Update(initial);

        var applied = projection.Expect(v => ChannelViewEditor.MoveDevice(v, "b", "a"));
        Assert.Equal(["b", "a"], projection.Current!.Devices.Select(d => d.Id));

        var (stale, _) = projection.Update(initial);
        Assert.Equal(["b", "a"], stale!.Devices.Select(d => d.Id));

        applied();
        var (settled, _) = projection.Update(initial);
        Assert.Equal(["a", "b"], settled!.Devices.Select(d => d.Id));
    }

    [Fact]
    public void Applies_preview_without_mutating_effective_view()
    {
        var projection = new ChannelProjection();
        projection.Update(View(0.5, "a", "b"));
        projection.Preview(v => ChannelViewEditor.MoveDevice(v, "b", "a"));

        Assert.Equal(["b", "a"], projection.Current!.Devices.Select(d => d.Id));
        Assert.Equal(["a", "b"], projection.Effective!.Devices.Select(d => d.Id));

        projection.Preview(null);
        Assert.Equal(["a", "b"], projection.Current!.Devices.Select(d => d.Id));
    }

    [Fact]
    public void Holds_pending_volume_until_server_matches()
    {
        var projection = new ChannelProjection();
        projection.Update(View(0.5));
        projection.SetPendingVolume(0.7);

        Assert.Null(projection.Update(View(0.6)).AcceptedVolume);
        Assert.Equal(0.70005, projection.Update(View(0.70005)).AcceptedVolume);
        Assert.Equal(0.2, projection.Update(View(0.2)).AcceptedVolume);
    }
}
