using PewPewBoomBoom.Core;
using PewPewBoomBoom.SteelSeries;

namespace PewPewBoomBoom.Tests;

public class Nova5ProtocolTests
{
    // Replies recorded from an Arctis Nova 5X.
    [Theory]
    [InlineData("00B003025F036464", true, 95, 1, 1)]
    [InlineData("00B002025F036464", false, 95, 1, 1)]
    [InlineData("00B003025E036410", true, 94, 1, 0.16)]
    [InlineData("00B003025E030064", true, 94, 0, 1)]
    [InlineData("00B003025E033364", true, 94, 0.51, 1)]
    public void Reads_recorded_replies(string hex, bool on, int battery, double game, double chat) =>
        Assert.Equal(new HeadsetStatus(on, battery, new BalanceDial(game, chat)), Nova5Protocol.Parse(Convert.FromHexString(hex)));

    [Theory]
    [InlineData("00B0030200036464", 0)]
    [InlineData("00B0030264036464", 100)]
    [InlineData("00B0030265036464", null)]
    [InlineData("00B00302FF036464", null)]
    public void Battery_is_unknown_when_the_reading_is_impossible(string hex, int? battery) =>
        Assert.Equal(new HeadsetStatus(true, battery, BalanceDial.Centered), Nova5Protocol.Parse(Convert.FromHexString(hex)));

    [Theory]
    [InlineData("")]
    [InlineData("00B003")]
    [InlineData("00B103025F036464")]
    [InlineData("01B003025F036464")]
    [InlineData("00B009025F036464")]
    [InlineData("00B003025F036564")]
    [InlineData("00B003025F0364FF")]
    public void Ignores_anything_else(string hex) => Assert.Null(Nova5Protocol.Parse(Convert.FromHexString(hex)));

    // Announcements recorded from an Arctis Nova 5X.
    [Theory]
    [InlineData("00455C64", true, 95, 0.92, 1)]
    [InlineData("00456400", true, 95, 1, 0)]
    [InlineData("00B90202", false, 95, 0.5, 1)]
    [InlineData("00B90302", true, 95, 0.5, 1)]
    [InlineData("00B75102", true, 81, 0.5, 1)]
    [InlineData("00B76502", true, null, 0.5, 1)]
    public void An_announcement_changes_only_its_own_part(string hex, bool on, int? battery, double game, double chat) =>
        Assert.Equal(
            new HeadsetStatus(on, battery, new BalanceDial(game, chat)),
            Nova5Protocol.Apply(new HeadsetStatus(true, 95, new BalanceDial(0.5, 1)), Convert.FromHexString(hex)));

    [Theory]
    [InlineData("")]
    [InlineData("0045")]
    [InlineData("01455C64")]
    [InlineData("00456564")]
    [InlineData("00456465")]
    [InlineData("00B90402")]
    [InlineData("00BB0302")]
    [InlineData("00B003025F036464")]
    public void Other_reports_are_not_announcements(string hex) =>
        Assert.Null(Nova5Protocol.Apply(new HeadsetStatus(true, 95, BalanceDial.Centered), Convert.FromHexString(hex)));

    [Fact]
    public void Request_is_only_the_status_command()
    {
        var request = Nova5Protocol.StatusRequest();
        Assert.Equal(65, request.Length);
        Assert.Equal(0xB0, request[1]);
        Assert.Equal(0xB0, request.Sum(b => b));
    }
}
