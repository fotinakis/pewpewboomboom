using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Tests;

public class DialGlideTests
{
    private readonly ManualTime _time = new();
    private readonly DialGlide _glide;

    public DialGlideTests() => _glide = new DialGlide(_time);

    private static void Expect(double game, double chat, BalanceDial? actual)
    {
        Assert.Equal(game, actual!.Game, 6);
        Assert.Equal(chat, actual.Chat, 6);
    }

    [Fact]
    public void Moves_evenly_to_a_new_reading()
    {
        _glide.Follow(new BalanceDial(1, 1));
        var reading = new BalanceDial(0.5, 1);
        Expect(1, 1, _glide.Follow(reading));
        Assert.True(_glide.IsMoving);
        _time.Advance(0.05);
        Expect(0.75, 1, _glide.Follow(reading));
        _time.Advance(0.05);
        Assert.Equal(reading, _glide.Follow(reading));
        Assert.False(_glide.IsMoving);
    }

    [Fact]
    public void Turns_from_where_it_is_when_the_reading_changes_halfway()
    {
        _glide.Follow(new BalanceDial(1, 1));
        _glide.Follow(new BalanceDial(0.5, 1));
        _time.Advance(0.05);
        var back = new BalanceDial(1, 1);
        Expect(0.75, 1, _glide.Follow(back));
        _time.Advance(0.05);
        Expect(0.875, 1, _glide.Follow(back));
    }

    [Fact]
    public void A_dial_that_appears_or_disappears_takes_effect_at_once()
    {
        Assert.Null(_glide.Follow(null));
        Assert.Equal(new BalanceDial(0.2, 1), _glide.Follow(new BalanceDial(0.2, 1)));
        Assert.False(_glide.IsMoving);
        _glide.Follow(new BalanceDial(1, 1));
        Assert.Null(_glide.Follow(null));
        Assert.False(_glide.IsMoving);
    }
}
