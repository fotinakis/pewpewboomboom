using System.Collections.Immutable;

namespace PewPewBoomBoom.Core;

/// <summary>Normalized Direct Form II Transposed biquad filter coefficients (a0 = 1).</summary>
public readonly record struct BiquadCoefficients(float B0, float B1, float B2, float A1, float A2)
{
    public static BiquadCoefficients Identity => new(1f, 0f, 0f, 0f, 0f);

    public bool IsIdentity =>
        B0 == 1f && B1 == 0f && B2 == 0f && A1 == 0f && A2 == 0f;
}

/// <summary>Pure RBJ Audio EQ Cookbook math shared by DSP compilation, response plotting, and unit tests.</summary>
public static class BiquadMath
{
    private const double MinGainEpsilon = 1e-4;
    private const double MaxAutoPreampCutDb = -18.0;
    private const int PreampSweepPoints = 128;

    public static BiquadCoefficients Calculate(EqBand band, double sampleRateHz)
    {
        if (!band.Enabled || Math.Abs(band.GainDb) < MinGainEpsilon || !double.IsFinite(sampleRateHz) || sampleRateHz <= 100.0)
        {
            return BiquadCoefficients.Identity;
        }

        var clamped = band.Clamp();
        var freq = Math.Clamp(clamped.FrequencyHz, EqBand.MinFrequencyHz, sampleRateHz * 0.48);
        var q = clamped.Q;
        var a = Math.Pow(10.0, clamped.GainDb / 40.0);
        var w0 = 2.0 * Math.PI * freq / sampleRateHz;
        var cosw = Math.Cos(w0);
        var sinw = Math.Sin(w0);
        var alpha = sinw / (2.0 * q);

        double b0, b1, b2, a0, a1, a2;
        switch (clamped.Type)
        {
            case EqFilterType.Peaking:
                b0 = 1.0 + (alpha * a);
                b1 = -2.0 * cosw;
                b2 = 1.0 - (alpha * a);
                a0 = 1.0 + (alpha / a);
                a1 = -2.0 * cosw;
                a2 = 1.0 - (alpha / a);
                break;

            case EqFilterType.LowShelf:
                {
                    var twoSqrtAAlpha = 2.0 * Math.Sqrt(a) * alpha;
                    b0 = a * ((a + 1.0) - ((a - 1.0) * cosw) + twoSqrtAAlpha);
                    b1 = 2.0 * a * ((a - 1.0) - ((a + 1.0) * cosw));
                    b2 = a * ((a + 1.0) - ((a - 1.0) * cosw) - twoSqrtAAlpha);
                    a0 = (a + 1.0) + ((a - 1.0) * cosw) + twoSqrtAAlpha;
                    a1 = -2.0 * ((a - 1.0) + ((a + 1.0) * cosw));
                    a2 = (a + 1.0) + ((a - 1.0) * cosw) - twoSqrtAAlpha;
                    break;
                }

            case EqFilterType.HighShelf:
                {
                    var twoSqrtAAlpha = 2.0 * Math.Sqrt(a) * alpha;
                    b0 = a * ((a + 1.0) + ((a - 1.0) * cosw) + twoSqrtAAlpha);
                    b1 = -2.0 * a * ((a - 1.0) + ((a + 1.0) * cosw));
                    b2 = a * ((a + 1.0) + ((a - 1.0) * cosw) - twoSqrtAAlpha);
                    a0 = (a + 1.0) - ((a - 1.0) * cosw) + twoSqrtAAlpha;
                    a1 = 2.0 * ((a - 1.0) - ((a + 1.0) * cosw));
                    a2 = (a + 1.0) - ((a - 1.0) * cosw) - twoSqrtAAlpha;
                    break;
                }

            default:
                return BiquadCoefficients.Identity;
        }

        return new BiquadCoefficients(
            (float)(b0 / a0),
            (float)(b1 / a0),
            (float)(b2 / a0),
            (float)(a1 / a0),
            (float)(a2 / a0));
    }

    /// <summary>Transfer function magnitude in dB using the half-angle form for accuracy at low and high frequencies.</summary>
    public static double MagnitudeDb(BiquadCoefficients c, double frequencyHz, double sampleRateHz)
    {
        if (c.IsIdentity || sampleRateHz <= 0)
        {
            return 0.0;
        }

        double b0 = c.B0, b1 = c.B1, b2 = c.B2, a1 = c.A1, a2 = c.A2;
        var w = 2.0 * Math.PI * frequencyHz / sampleRateHz;
        var s = Math.Sin(w * 0.5);
        var phi = s * s;

        var numSum = b0 + b1 + b2;
        var num = (numSum * numSum) - (4.0 * ((b0 * b1) + (4.0 * b0 * b2) + (b1 * b2)) * phi) + (16.0 * b0 * b2 * phi * phi);

        var denSum = 1.0 + a1 + a2;
        var den = (denSum * denSum) - (4.0 * (a1 + (4.0 * a2) + (a1 * a2)) * phi) + (16.0 * a2 * phi * phi);

        var magSq = Math.Max(num, 1e-24) / Math.Max(den, 1e-24);
        return 10.0 * Math.Log10(magSq);
    }

    public static double TotalResponseDb(IReadOnlyList<EqBand> bands, double preampDb, double frequencyHz, double sampleRateHz)
    {
        var total = preampDb;
        for (var i = 0; i < bands.Count; i++)
        {
            var coeffs = Calculate(bands[i], sampleRateHz);
            if (!coeffs.IsIdentity)
            {
                total += MagnitudeDb(coeffs, frequencyHz, sampleRateHz);
            }
        }

        return total;
    }

    /// <summary>Computes negative preamp gain to keep the peak summed response at or below 0 dB.</summary>
    public static double ComputeAutoPreampDb(IReadOnlyList<EqBand> bands, double sampleRateHz = 48000.0)
    {
        List<BiquadCoefficients> stages = [];
        for (var i = 0; i < bands.Count; i++)
        {
            var coeffs = Calculate(bands[i], sampleRateHz);
            if (!coeffs.IsIdentity)
            {
                stages.Add(coeffs);
            }
        }

        if (stages.Count == 0)
        {
            return 0.0;
        }

        var maxGainDb = 0.0;
        var logMin = Math.Log(EqBand.MinFrequencyHz);
        var logMax = Math.Log(Math.Min(EqBand.MaxFrequencyHz, sampleRateHz * 0.48));
        for (var i = 0; i < PreampSweepPoints; i++)
        {
            var freq = Math.Exp(logMin + ((logMax - logMin) * i / (PreampSweepPoints - 1)));
            var gainDb = SumMagnitudeDb(stages, freq, sampleRateHz);
            if (gainDb > maxGainDb)
            {
                maxGainDb = gainDb;
            }
        }

        for (var i = 0; i < bands.Count; i++)
        {
            if (bands[i].Enabled)
            {
                var freq = Math.Clamp(bands[i].FrequencyHz, EqBand.MinFrequencyHz, sampleRateHz * 0.48);
                var gainDb = SumMagnitudeDb(stages, freq, sampleRateHz);
                if (gainDb > maxGainDb)
                {
                    maxGainDb = gainDb;
                }
            }
        }

        return maxGainDb > 0.01 ? Math.Clamp(-maxGainDb, MaxAutoPreampCutDb, 0.0) : 0.0;
    }

    public static CompiledChannelEq Compile(ResolvedChannelEq eq, double sampleRateHz)
    {
        if (!eq.IsActive)
        {
            return new CompiledChannelEq(false, 1f, []);
        }

        var builder = ImmutableArray.CreateBuilder<BiquadCoefficients>(eq.EffectiveBands.Length);
        foreach (var band in eq.EffectiveBands)
        {
            var coeffs = Calculate(band, sampleRateHz);
            if (!coeffs.IsIdentity)
            {
                builder.Add(coeffs);
            }
        }

        if (builder.Count == 0)
        {
            return new CompiledChannelEq(false, 1f, []);
        }

        var preampLinear = MathF.Pow(10f, (float)(eq.PreampDb / 20.0));
        return new CompiledChannelEq(true, preampLinear, builder.ToImmutable());
    }

    /// <summary>
    /// Processes interleaved float32 PCM in place using Direct Form II Transposed biquad stages.
    /// <paramref name="state"/> must have length at least <c>stages.Length * channels * 2</c>.
    /// </summary>
    public static void ProcessInPlace(
        Span<float> interleaved,
        int channels,
        ReadOnlySpan<BiquadCoefficients> stages,
        float preampLinear,
        Span<float> state)
    {
        if (channels <= 0 || interleaved.IsEmpty)
        {
            return;
        }

        var frames = interleaved.Length / channels;
        if (preampLinear != 1f)
        {
            for (var i = 0; i < frames * channels; i++)
            {
                interleaved[i] *= preampLinear;
            }
        }

        for (var s = 0; s < stages.Length; s++)
        {
            var c = stages[s];
            var stageStateOffset = s * channels * 2;
            for (var ch = 0; ch < channels; ch++)
            {
                var z1 = state[stageStateOffset + (ch * 2)];
                var z2 = state[stageStateOffset + (ch * 2) + 1];
                for (var frame = 0; frame < frames; frame++)
                {
                    var idx = (frame * channels) + ch;
                    var x = interleaved[idx];
                    var y = (c.B0 * x) + z1;
                    z1 = (c.B1 * x) - (c.A1 * y) + z2;
                    z2 = (c.B2 * x) - (c.A2 * y);
                    interleaved[idx] = y;
                }

                state[stageStateOffset + (ch * 2)] = z1;
                state[stageStateOffset + (ch * 2) + 1] = z2;
            }
        }
    }

    private static double SumMagnitudeDb(List<BiquadCoefficients> stages, double frequencyHz, double sampleRateHz)
    {
        var sum = 0.0;
        for (var i = 0; i < stages.Count; i++)
        {
            sum += MagnitudeDb(stages[i], frequencyHz, sampleRateHz);
        }

        return sum;
    }
}
