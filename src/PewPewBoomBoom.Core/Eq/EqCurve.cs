using System.Collections.Immutable;

namespace PewPewBoomBoom.Core.Eq;

/// <summary>How much each band is raised or lowered, in dB from low to high. Always one gain for every band.</summary>
public sealed class EqCurve : IEquatable<EqCurve>
{
    public const double MaxGain = 12;

    private readonly ImmutableArray<double> _gains;

    /// <summary>Missing bands are flat and extra ones are dropped, because the gains can come from a hand-edited file.</summary>
    public EqCurve(IEnumerable<double> gains) =>
        _gains = [.. gains.Concat(Enumerable.Repeat(0.0, Frequencies.Length)).Take(Frequencies.Length).Select(InRange)];

    /// <summary>The middle of each band, in Hz.</summary>
    public static ImmutableArray<int> Frequencies { get; } = [31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000];

    public static EqCurve Flat { get; } = new([]);

    public IReadOnlyList<double> Gains => _gains;

    public EqCurve With(int band, double gain) => new(_gains.SetItem(band, gain));

    public bool Equals(EqCurve? other) => other is not null && _gains.AsSpan().SequenceEqual(other._gains.AsSpan());

    public override bool Equals(object? obj) => Equals(obj as EqCurve);

    public override int GetHashCode() => _gains.Aggregate(0, HashCode.Combine);

    private static double InRange(double gain) => double.IsFinite(gain) ? Math.Clamp(gain, -MaxGain, MaxGain) : 0;
}

/// <summary>One channel's equalizer. Switching it off keeps the curve.</summary>
public sealed record EqSettings(bool IsOn, EqCurve Curve)
{
    public static EqSettings Off { get; } = new(false, EqCurve.Flat);
}
