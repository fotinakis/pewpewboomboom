using PewPewBoomBoom.SteelSeries;

namespace PewPewBoomBoom.Tests;

public class HeadsetModelTests
{
    [Fact]
    public void Matches_only_matching_vendor_product_and_interface()
    {
        var model = Assert.Single(HeadsetModels.All);
        Assert.True(model.MatchesPath(@"\\?\hid#vid_1038&pid_2264&mi_03#7&1234", model.Status));
        Assert.True(model.MatchesPath(@"\\?\HID#VID_1038&PID_2264&MI_05#7&1234", model.Announcements));
        Assert.False(model.MatchesPath(@"\\?\hid#vid_1038&pid_2264&mi_05#7&1234", model.Status));
        Assert.False(model.MatchesPath(@"\\?\hid#vid_1038&pid_9999&mi_03#7&1234", model.Status));
        Assert.False(model.MatchesPath(@"\\?\hid#vid_0000&pid_2264&mi_03#7&1234", model.Status));
    }

    [Fact]
    public void Nova5_protocol_instance_matches_static_helpers()
    {
        var protocol = Nova5Protocol.Instance;
        Assert.Equal(Nova5Protocol.StatusRequest(), protocol.StatusRequest());
        byte[] reply = [0, 0xB0, 3, 2, 80, 3, 100, 50];
        var status = protocol.Parse(reply);
        Assert.Equal(Nova5Protocol.Parse(reply), status);
        byte[] dial = [0, 0x45, 40, 60];
        Assert.Equal(Nova5Protocol.Apply(status!, dial), protocol.Apply(status!, dial));
    }
}
