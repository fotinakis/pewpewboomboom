using PewPewBoomBoom.SteelSeries;

namespace PewPewBoomBoom.Tests;

public class StatusPaceTests
{
    [Fact]
    public void Asks_often_until_the_headset_announces_and_again_after_a_change_it_did_not_announce()
    {
        var often = TimeSpan.FromMilliseconds(5);
        var rarely = TimeSpan.FromMinutes(5);
        var pace = new StatusPace(often, rarely);
        Assert.Equal(often, pace.Wait);
        pace.Answered(isNews: false);
        Assert.Equal(often, pace.Wait);

        pace.Announced();
        Assert.Equal(rarely, pace.Wait);
        pace.Answered(isNews: false);
        Assert.Equal(rarely, pace.Wait);

        pace.Answered(isNews: true);
        Assert.Equal(often, pace.Wait);
        pace.Announced();
        Assert.Equal(rarely, pace.Wait);
    }
}
