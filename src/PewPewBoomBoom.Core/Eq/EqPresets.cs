using System.Collections.Immutable;

namespace PewPewBoomBoom.Core.Eq;

public sealed record EqPreset(string Name, EqCurve Curve);

/// <summary>Curves to start from.</summary>
public static class EqPresets
{
    public static ImmutableArray<EqPreset> All { get; } =
    [
        new("Flat", EqCurve.Flat),
        new("Bass", new([6, 5, 4, 2, 0, 0, 0, 0, 0, 0])),
        new("Voice", new([-6, -4, -2, 0, 1, 2, 4, 4, 2, 0])),
        new("Treble", new([0, 0, 0, 0, 0, 1, 2, 4, 5, 6])),
    ];

    /// <returns>Null for a curve the user made.</returns>
    public static EqPreset? Find(EqCurve curve) => All.FirstOrDefault(p => p.Curve.Equals(curve));
}
