using PewPewBoomBoom.Core;

namespace PewPewBoomBoom.Tests;

public class BiquadMathTests
{
    private const double SampleRate = 48000.0;

    [Fact]
    public void Flat_or_disabled_band_returns_identity()
    {
        Assert.True(BiquadMath.Calculate(new EqBand(EqFilterType.Peaking, 1000, 0, 1.0), SampleRate).IsIdentity);
        Assert.True(BiquadMath.Calculate(new EqBand(EqFilterType.Peaking, 1000, 6.0, 1.0, Enabled: false), SampleRate).IsIdentity);
        Assert.True(BiquadMath.Calculate(new EqBand(EqFilterType.LowShelf, 100, 4.0, 0.71), 0).IsIdentity);
    }

    [Theory]
    [InlineData(EqFilterType.Peaking, 1000, 4.0, 1.4, 1000)]
    [InlineData(EqFilterType.Peaking, 2400, -3.5, 2.0, 2400)]
    [InlineData(EqFilterType.LowShelf, 120, -4.5, 0.707, 40)]
    [InlineData(EqFilterType.LowShelf, 120, 3.0, 0.707, 2000)]
    [InlineData(EqFilterType.HighShelf, 6000, 3.5, 0.707, 16000)]
    [InlineData(EqFilterType.HighShelf, 6000, -3.0, 0.707, 300)]
    public void Processed_sine_wave_matches_magnitude_formula(
        EqFilterType type,
        double bandHz,
        double gainDb,
        double q,
        double probeHz)
    {
        var band = new EqBand(type, bandHz, gainDb, q);
        var coeffs = BiquadMath.Calculate(band, SampleRate);
        var expectedDb = BiquadMath.MagnitudeDb(coeffs, probeHz, SampleRate);
        var measuredDb = MeasureSineGainDb([coeffs], 1f, probeHz, channels: 2);

        Assert.InRange(Math.Abs(measuredDb - expectedDb), 0, 0.1);
    }

    [Fact]
    public void Multichannel_preset_plus_tilt_matches_total_response_across_all_channels()
    {
        var settings = new ChannelEqSettings
        {
            Enabled = true,
            PresetId = EqPresets.BattlefieldId,
            Tilt = new EqTilt(BassDb: -1.5, ClarityDb: 1.0, TrebleDb: 0.5),
        };
        var resolved = EqResolver.Resolve(ChannelId.Game, settings, []);
        var compiled = BiquadMath.Compile(resolved, SampleRate);

        Assert.True(compiled.IsActive);
        foreach (var probeHz in new[] { 60.0, 250.0, 1000.0, 2500.0, 8000.0 })
        {
            var expectedDb = BiquadMath.TotalResponseDb(resolved.EffectiveBands, resolved.PreampDb, probeHz, SampleRate);
            var measuredDb = MeasureSineGainDb(compiled.Stages.AsSpan(), compiled.PreampLinear, probeHz, channels: 6);
            Assert.InRange(Math.Abs(measuredDb - expectedDb), 0, 0.1);
        }
    }

    [Fact]
    public void High_frequency_band_clamps_safely_below_nyquist()
    {
        var band = new EqBand(EqFilterType.Peaking, 20000, 3.0, 1.0);
        var coeffs = BiquadMath.Calculate(band, 32000.0);
        Assert.False(coeffs.IsIdentity);
        Assert.True(float.IsFinite(coeffs.B0) && float.IsFinite(coeffs.A1) && float.IsFinite(coeffs.A2));
    }

    [Fact]
    public void Auto_preamp_prevents_summed_boost_above_zero_db()
    {
        var boost = EqPresets.Overwatch.Bands.AddRange(new EqTilt(ClarityDb: 4.0).ToBands());
        var preampDb = BiquadMath.ComputeAutoPreampDb(boost, SampleRate);
        Assert.True(preampDb < -3.0);

        var maxDb = Enumerable.Range(0, 200)
            .Select(i => 20.0 * Math.Pow(1000.0, i / 199.0))
            .Max(f => BiquadMath.TotalResponseDb(boost, preampDb, f, SampleRate));
        Assert.True(maxDb <= 0.05);

        Assert.Equal(0.0, BiquadMath.ComputeAutoPreampDb(EqPresets.Off.Bands, SampleRate));
        Assert.Equal(0.0, BiquadMath.ComputeAutoPreampDb([new EqBand(EqFilterType.LowShelf, 100, -4.0, 0.71)], SampleRate));
    }

    private static double MeasureSineGainDb(ReadOnlySpan<BiquadCoefficients> stages, float preampLinear, double freqHz, int channels)
    {
        const int settleFrames = 24000;
        const int measureFrames = 12000;
        const int totalFrames = settleFrames + measureFrames;
        const float amplitude = 0.25f;

        var buffer = new float[totalFrames * channels];
        var phaseStep = 2.0 * Math.PI * freqHz / SampleRate;
        for (var frame = 0; frame < totalFrames; frame++)
        {
            var sample = amplitude * MathF.Sin((float)(frame * phaseStep));
            for (var ch = 0; ch < channels; ch++)
            {
                buffer[(frame * channels) + ch] = sample;
            }
        }

        var state = new float[stages.Length * channels * 2];
        BiquadMath.ProcessInPlace(buffer, channels, stages, preampLinear, state);

        var inputSq = amplitude * amplitude * 0.5;
        var sumSq = new double[channels];
        for (var frame = settleFrames; frame < totalFrames; frame++)
        {
            for (var ch = 0; ch < channels; ch++)
            {
                var s = buffer[(frame * channels) + ch];
                sumSq[ch] += s * s;
            }
        }

        var firstRmsDb = 10.0 * Math.Log10((sumSq[0] / measureFrames) / inputSq);
        for (var ch = 1; ch < channels; ch++)
        {
            var chDb = 10.0 * Math.Log10((sumSq[ch] / measureFrames) / inputSq);
            Assert.InRange(Math.Abs(chDb - firstRmsDb), 0, 1e-4);
        }

        return firstRmsDb;
    }
}
