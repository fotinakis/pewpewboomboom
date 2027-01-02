using PewPewBoomBoom.App;

namespace PewPewBoomBoom.App.Tests;

public class EqCurveMathTests
{
    [Theory]
    [InlineData(20.0)]
    [InlineData(100.0)]
    [InlineData(1000.0)]
    [InlineData(10000.0)]
    [InlineData(20000.0)]
    public void Frequency_and_x_round_trip_logarithmically(double hz)
    {
        var x = EqCurveMath.FrequencyToX(hz, 600);
        Assert.InRange(x, 0, 600);
        var back = EqCurveMath.XToFrequency(x, 600);
        Assert.InRange(Math.Abs(back - hz), 0, hz * 1e-6);
    }

    [Theory]
    [InlineData(-12.0, 200.0)]
    [InlineData(0.0, 100.0)]
    [InlineData(12.0, 0.0)]
    public void Gain_maps_to_expected_y_and_round_trips(double db, double expectedY)
    {
        var y = EqCurveMath.GainToY(db, 200);
        Assert.Equal(expectedY, y, 6);
        Assert.Equal(db, EqCurveMath.YToGain(y, 200), 6);
    }

    [Fact]
    public void Clamps_out_of_bounds_and_formats_labels()
    {
        Assert.Equal(EqCurveMath.MinHz, EqCurveMath.XToFrequency(-50, 400));
        Assert.Equal(EqCurveMath.MaxHz, EqCurveMath.XToFrequency(900, 400));
        Assert.Equal(EqCurveMath.MaxDb, EqCurveMath.YToGain(-20, 200));
        Assert.Equal(EqCurveMath.MinDb, EqCurveMath.YToGain(500, 200));

        Assert.Equal("80 Hz", EqCurveMath.FormatFrequency(80));
        Assert.Equal("2.4 kHz", EqCurveMath.FormatFrequency(2400));
        Assert.Equal("+2.5 dB", EqCurveMath.FormatGain(2.4));
        Assert.Equal("-1.5 dB", EqCurveMath.FormatGain(-1.5));
        Assert.Equal("0 dB", EqCurveMath.FormatGain(0.02));
    }
}
