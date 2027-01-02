using System.Globalization;

namespace PewPewBoomBoom.App;

/// <summary>Pure coordinate mapping and label formatting for the interactive EQ curve.</summary>
public static class EqCurveMath
{
    public const double MinHz = 20.0;
    public const double MaxHz = 20000.0;
    public const double MinDb = -12.0;
    public const double MaxDb = 12.0;

    private static readonly double LogRatio = Math.Log(MaxHz / MinHz);

    public static double FrequencyToX(double freqHz, double width)
    {
        if (width <= 0 || !double.IsFinite(freqHz))
        {
            return 0;
        }

        var clamped = Math.Clamp(freqHz, MinHz, MaxHz);
        return Math.Log(clamped / MinHz) / LogRatio * width;
    }

    public static double XToFrequency(double x, double width)
    {
        if (width <= 0 || !double.IsFinite(x))
        {
            return MinHz;
        }

        var t = Math.Clamp(x / width, 0.0, 1.0);
        return t <= 0.0 ? MinHz : t >= 1.0 ? MaxHz : MinHz * Math.Exp(t * LogRatio);
    }

    public static double GainToY(double gainDb, double height)
    {
        if (height <= 0 || !double.IsFinite(gainDb))
        {
            return height * 0.5;
        }

        var clamped = Math.Clamp(gainDb, MinDb, MaxDb);
        return (MaxDb - clamped) / (MaxDb - MinDb) * height;
    }

    public static double YToGain(double y, double height)
    {
        if (height <= 0 || !double.IsFinite(y))
        {
            return 0.0;
        }

        var t = Math.Clamp(y / height, 0.0, 1.0);
        return MaxDb - (t * (MaxDb - MinDb));
    }

    public static string FormatFrequency(double freqHz) =>
        freqHz >= 1000.0
            ? string.Create(CultureInfo.InvariantCulture, $"{freqHz / 1000.0:0.#} kHz")
            : string.Create(CultureInfo.InvariantCulture, $"{Math.Round(freqHz):0} Hz");

    public static string FormatGain(double db)
    {
        var rounded = Math.Round(db * 2.0) / 2.0;
        return Math.Abs(rounded) < 0.05
            ? "0 dB"
            : string.Create(CultureInfo.InvariantCulture, $"{rounded:+0.#;-0.#} dB");
    }
}
