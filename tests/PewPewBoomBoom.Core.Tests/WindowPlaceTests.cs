using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Tests;

public class WindowFitterTests
{
    private static readonly ScreenArea Main = new(0, 0, 1920, 1040, 1);
    private static readonly ScreenArea Right = new(1920, 0, 3840, 2080, 1.5);
    private static readonly ScreenArea Left = new(-1920, 0, 1920, 1040, 1);

    [Theory]
    [InlineData(100, 50, 1160, 900)]
    [InlineData(-7, 0, 974, 1047)]
    [InlineData(-600, 50, 1160, 900)]
    [InlineData(-1800, 50, 1160, 900)]
    public void A_place_that_can_be_seen_stays_exactly(int x, int y, int width, int height)
    {
        var place = new WindowPlace(x, y, width, height, 1, true);
        Assert.Equal(place, WindowFitter.Fit(place, [Main, Left]));
    }

    [Theory]
    [InlineData(3000, 100, 760, 100)]
    [InlineData(-1800, 100, 0, 100)]
    [InlineData(200, 5000, 200, 140)]
    [InlineData(1500, -500, 760, 0)]
    [InlineData(int.MaxValue, int.MinValue, 760, 0)]
    public void Any_other_place_moves_onto_the_screen(int x, int y, int fittedX, int fittedY) =>
        Assert.Equal(new WindowPlace(fittedX, fittedY, 1160, 900, 1), WindowFitter.Fit(new WindowPlace(x, y, 1160, 900, 1), [Main]));

    [Fact]
    public void A_window_from_a_missing_screen_goes_to_the_closest_one() =>
        Assert.Equal(new WindowPlace(-1160, 100, 1160, 900, 1), WindowFitter.Fit(new WindowPlace(50, 100, 1160, 900, 1), [new ScreenArea(4000, 0, 1920, 1040, 1), Left]));

    [Fact]
    public void A_window_keeps_its_size_to_the_eye_on_a_screen_with_other_scaling()
    {
        Assert.Equal(new WindowPlace(2000, 100, 1740, 1350, 1.5), WindowFitter.Fit(new WindowPlace(2000, 100, 1160, 900, 1), [Main, Right]));
        Assert.Equal(new WindowPlace(760, 100, 1160, 900, 1, true), WindowFitter.Fit(new WindowPlace(2000, 100, 1740, 1350, 1.5, true), [Main]));
    }

    [Fact]
    public void A_window_that_is_too_big_shrinks() =>
        Assert.Equal(new WindowPlace(0, 0, 1920, 1040, 1), WindowFitter.Fit(new WindowPlace(300, 300, 3000, 2000, 1), [Main]));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(1e-20)]
    public void An_invalid_or_extreme_scale_never_overflows(double scale)
    {
        var fitted = WindowFitter.Fit(new WindowPlace(100, 100, 1160, 900, scale), [Main]);
        Assert.Equal(1, fitted.Scale);
        Assert.InRange(fitted.Width, 1, Main.Width);
        Assert.InRange(fitted.Height, 1, Main.Height);
    }

    [Fact]
    public void Nothing_changes_without_screens()
    {
        var place = new WindowPlace(1, 2, 3, 4, 1);
        Assert.Equal(place, WindowFitter.Fit(place, []));
        Assert.Null(WindowFitter.ScreenOf(place, []));
    }

    [Fact]
    public void A_window_across_two_screens_belongs_to_the_one_that_shows_most() =>
        Assert.Equal(Right, WindowFitter.ScreenOf(new WindowPlace(1800, 0, 1160, 900, 1), [Main, Right]));
}
