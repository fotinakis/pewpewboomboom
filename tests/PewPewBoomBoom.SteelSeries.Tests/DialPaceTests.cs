using PewPewBoomBoom.Core;
using PewPewBoomBoom.SteelSeries;

namespace PewPewBoomBoom.Tests;

public class DialPaceTests
{
    private static readonly TimeSpan Resting = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan Moving = TimeSpan.FromMilliseconds(15);

    [Fact]
    public void Speeds_up_while_the_dial_moves_and_settles_after()
    {
        var time = new ManualTime();
        var pace = new DialPace(Resting, Moving, time);
        var centered = new BalanceDial(1, 1);
        var turned = new BalanceDial(1, 0.9);
        Assert.Equal(Resting, pace.Next(centered));
        Assert.Equal(Resting, pace.Next(centered));
        Assert.Equal(Moving, pace.Next(turned));
        time.Advance(0.9);
        Assert.Equal(Moving, pace.Next(turned));
        Assert.Equal(Moving, pace.Next(centered));
        time.Advance(0.9);
        Assert.Equal(Moving, pace.Next(centered));
        time.Advance(0.2);
        Assert.Equal(Resting, pace.Next(centered));
        Assert.Equal(Resting, pace.Resting);
    }
}
